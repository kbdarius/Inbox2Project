using System.Text.Json;
using Inbox2Project.Models;
using Inbox2Project.Services;

namespace Inbox2Project.OutlookBridge;

internal sealed class EmailChatForm : Form
{
    private readonly OutlookChatActions outlook = new();
    private readonly List<EmailAssistant.Turn> history = new();
    private readonly ProjectSelectionResult? project;
    private OutlookItemSelection mail;
    private OutlookReplyTarget? target;
    private EmailAssistant.Response? proposal;
    private CancellationTokenSource? active;
    private string? contextPath;
    private bool trackerFollowup;

    private readonly Label subject = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    private readonly CheckBox context = new() { AutoSize = true, Margin = new Padding(3, 9, 6, 3) };
    private readonly CheckBox hermes = new() { Text = "Hermes", AutoSize = true, Margin = new Padding(3, 9, 6, 3),
        Checked = HermesEmailClient.Installed, AccessibleDescription = "Local Hermes host using ChatGPT subscription" };
    private readonly RichTextBox transcript = new() { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle, DetectUrls = false, HideSelection = false };
    private readonly TextBox input = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
        PlaceholderText = "Ask about the email, summarize it, search my inbox or write a reply…", MaxLength = 8000 };
    private readonly Button ask = new() { Text = "Ask", Dock = DockStyle.Fill, BackColor = Color.Teal, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
    private readonly Button action = new() { AutoSize = true, Visible = false };
    private readonly Button selected = new() { Text = "Use selected result", AutoSize = true, Visible = false };
    private readonly Button original = new() { Text = "Back to original", AutoSize = true, Visible = false };
    private readonly Button copy = new() { Text = "Copy answer", AutoSize = true, Visible = false };
    private readonly FlowLayoutPanel tools = new() { Dock = DockStyle.Fill, AutoSize = true };
    private readonly FlowLayoutPanel actions = new() { Dock = DockStyle.Fill, AutoSize = true };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = Color.DimGray, UseMnemonic = false };

    public EmailChatForm(OutlookItemSelection saved, ProjectSelectionResult? destination, OutlookReplyTarget? savedTarget)
    {
        project = destination;
        mail = saved;
        target = savedTarget;
        Text = AppInfo.WindowTitle("Email chat");
        Font = new Font("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(600, 480);
        ClientSize = new Size(760, 620);
        BackColor = Color.FromArgb(242, 246, 250);
        subject.Font = new Font(Font, FontStyle.Bold);
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 2, RowCount = 6 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 94));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        Controls.Add(panel);
        void Span(Control control, int row)
        {
            panel.Controls.Add(control, 0, row);
            panel.SetColumnSpan(control, 2);
        }
        Span(subject, 0);
        Span(tools, 1);
        Span(transcript, 2);
        Span(actions, 3);
        panel.Controls.Add(input, 0, 4);
        panel.Controls.Add(ask, 1, 4);
        Span(status, 5);
        var browse = new Button { Text = "Context…", AutoSize = true };
        var model = new Button { Text = "Model…", AutoSize = true };
        tools.Controls.AddRange([hermes, context, browse, model, original]);
        void ResetScope()
        {
            trackerFollowup = false;
            history.Clear();
            proposal = null;
            action.Visible = copy.Visible = false;
            model.Enabled = !hermes.Checked;
        }
        hermes.CheckedChanged += (_, _) => ResetScope();
        context.CheckedChanged += (_, _) => ResetScope();
        model.Enabled = !hermes.Checked;
        actions.Controls.AddRange([action, selected, copy]);
        SwitchTo(saved, savedTarget);
        SetContext(null);
        var autoDetect = project != null;
        Shown += async (_, _) =>
        {
            if (project == null || !autoDetect) return;
            try
            {
                var detected = await Task.Run(() => EmailAssistant.FindContext(project.ProjectPath))
                    .WaitAsync(TimeSpan.FromSeconds(5));
                if (autoDetect && Visible && !IsDisposed && active == null && history.Count == 0) SetContext(detected);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException or ArgumentException)
            {
                if (autoDetect && Visible && !IsDisposed) status.Text = "Context unavailable. Choose a file or ask with email only.";
            }
        };
        browse.Click += (_, _) =>
        {
            autoDetect = false;
            using var picker = new ContextPickerForm(contextPath, project?.ProjectPath);
            if (picker.ShowDialog(this) == DialogResult.OK) { ResetScope(); SetContext(picker.SelectedPath); }
        };
        model.Click += (_, _) => { using var picker = new SubscriptionModelForm(); picker.ShowDialog(this); };
        original.Click += (_, _) =>
        {
            SwitchTo(saved, savedTarget);
            original.Visible = false;
        };
        selected.Click += (_, _) => WithOutlook(() =>
        {
            var result = outlook.ReadSelectedResult();
            autoDetect = false;
            SwitchTo(result.Mail, result.Target);
            original.Visible = true;
            context.Checked = false;
        });
        action.Click += async (_, _) =>
        {
            if (proposal?.Action == "tracker") await ReviewTrackerAsync();
            else WithOutlook(ApplyProposal);
        };
        copy.Click += (_, _) =>
        {
            if (proposal == null) return;
            try { Clipboard.SetText(proposal.Text); status.Text = "Copied."; }
            catch (System.Runtime.InteropServices.ExternalException) { status.Text = "Clipboard unavailable. Select text and press Ctrl+C."; }
        };
        ask.Click += async (_, _) =>
        {
            if (active != null) active.Cancel();
            else await AskAsync();
        };
        input.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || e.Shift) return;
            e.SuppressKeyPress = true;
            if (active == null) await AskAsync();
        };
        Shown += (_, _) => input.Focus();
        FormClosing += (_, _) => { autoDetect = false; active?.Cancel(); };
        Disposed += (_, _) => outlook.Dispose();
    }

    private void SetContext(string? path)
    {
        contextPath = path;
        context.Enabled = context.Checked = path != null;
        context.Text = path == null ? "Email only" : "Use " + Path.GetFileName(path);
        context.AccessibleDescription = path;
        context.UseMnemonic = false;
    }

    private void SwitchTo(OutlookItemSelection item, OutlookReplyTarget? replyTarget)
    {
        trackerFollowup = false;
        mail = item;
        target = replyTarget;
        subject.Text = item.ItemType == OutlookItemType.MailItem
            ? $"{item.Sender}  ·  {item.Subject}" : "AI Chat  ·  No email selected";
        proposal = null;
        action.Visible = copy.Visible = false;
        // Keep earlier exchanges visible, but never use another message's history to draft a reply.
        history.Clear();
        if (item.ItemType == OutlookItemType.Unknown)
            Append("AI Chat", "Search your inbox or compose a new message. Select an Outlook result to discuss it here.");
        else Append("Active email", $"{item.Subject}\nFrom {item.Sender} · {item.ReceivedAt:g}");
        status.Text = "Enter to ask · Shift+Enter for a new line · Attachments excluded";
    }

    private void Append(string speaker, string text)
    {
        transcript.SelectionStart = transcript.TextLength;
        transcript.SelectionLength = 0;
        transcript.SelectionColor = speaker == "You" ? Color.DarkSlateGray : Color.FromArgb(25, 92, 143);
        using var bold = new Font(Font, FontStyle.Bold);
        transcript.SelectionFont = bold;
        transcript.AppendText(speaker + "\n");
        transcript.SelectionFont = Font;
        transcript.SelectionColor = Color.FromArgb(27, 39, 50);
        transcript.AppendText(text.Trim() + "\n\n");
        transcript.ScrollToCaret();
    }

    private async Task AskAsync()
    {
        var question = input.Text.Trim();
        if (question.Length == 0) return;
        using var request = new CancellationTokenSource(TimeSpan.FromMinutes(hermes.Checked ? 4 : 2));
        active = request;
        tools.Enabled = actions.Enabled = input.Enabled = false;
        ask.Text = "Stop";
        status.Text = hermes.Checked ? "Starting local Hermes · ChatGPT subscription…" : "Waiting for ChatGPT…";
        action.Visible = copy.Visible = false;
        proposal = null;
        try
        {
            var tracker = hermes.Checked && target != null &&
                (System.Text.RegularExpressions.Regex.IsMatch(question, @"(?i)\b(update|mark|add|record)\b.*\bavailability\s+tracker\b")
                 || trackerFollowup && System.Text.RegularExpressions.Regex.IsMatch(question, @"\b20\d\d\b"));
            if (tracker || hermes.Checked) target?.Verify();
            var query = tracker && trackerFollowup ? "Availability tracker update clarification: " + question : question;
            var answer = await EmailAssistant.ChatAsync(mail, project, context.Checked ? contextPath : null,
                history, query, request.Token, hermes.Checked);
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed || !Visible) return;
            if (hermes.Checked) target?.Verify();
            trackerFollowup = tracker && string.IsNullOrWhiteSpace(answer.Query);
            if (tracker && answer.Action == "answer" && !trackerFollowup)
                answer = answer with { Action = "tracker" };
            history.Add(new("user", question));
            history.Add(new("assistant", JsonSerializer.Serialize(answer)));
            while (history.Count > 2 && history.Sum(t => t.Text.Length) > 32000) history.RemoveRange(0, 2);
            Append("You", question);
            input.Clear();
            proposal = answer;
            var details = answer.Action switch
            {
                "search" => "\n\nOutlook search: " + answer.Query,
                "compose" => $"\n\nTo: {answer.To}\nSubject: {answer.Subject}",
                "reply" => "\n\nReply to the active email in Outlook",
                _ => ""
            };
            Append(hermes.Checked ? "Hermes" : "ChatGPT", answer.Text + details);
            copy.Visible = true;
            action.Text = answer.Action switch
            {
                "search" => "Search inbox in Outlook",
                "tracker" => "Preview availability changes",
                "reply" when target != null => "Review reply in Outlook",
                "compose" => "Review email in Outlook",
                _ => ""
            };
            action.Visible = action.Text.Length > 0;
            status.Text = answer.Action switch
            {
                "reply" when target == null => "Original message unavailable. Copy the reply to Outlook.",
                "reply" or "compose" => "Review saves a draft. Use Send in Outlook when ready.",
                "search" => "Run the search, then select a result in Outlook to use it here.",
                _ => "Ask a follow-up or select text to copy."
            };
        }
        catch (Exception ex)
        {
            if (!IsDisposed && Visible)
                status.Text = request.IsCancellationRequested ? "Stopped or timed out. Your question is still here." : ex.Message;
        }
        finally
        {
            active = null;
            if (!IsDisposed)
            {
                ask.Text = "Ask";
                tools.Enabled = actions.Enabled = input.Enabled = true;
                if (Visible) input.Focus();
                else status.Text = "Stopped. Your question is still here.";
            }
        }
    }

    private async Task ReviewTrackerAsync()
    {
        if (target == null || proposal == null || active != null) return;
        using var request = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        active = request;
        tools.Enabled = actions.Enabled = input.Enabled = false;
        ask.Text = "Stop";
        status.Text = "Checking the open tracker…";
        try
        {
            target.Verify();
            var result = await HermesEmailClient.ReviewTrackerAsync(mail.Sender, proposal.Query, preview =>
            {
                request.Token.ThrowIfCancellationRequested();
                target.Verify();
                if (MessageBox.Show(this, preview + "\n\nApply these fills and save?", "Review availability",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return false;
                target.Verify();
                ask.Enabled = false;
                status.Text = "Saving and verifying in Excel…";
                return true;
            }, request.Token);
            if (!IsDisposed) { Append("Hermes", result); status.Text = result; }
        }
        catch (Exception ex)
        {
            if (!IsDisposed) Append("Hermes", request.IsCancellationRequested ? "Preview stopped." : ex.Message);
        }
        finally
        {
            active = null;
            if (!IsDisposed)
            {
                tools.Enabled = actions.Enabled = input.Enabled = ask.Enabled = true;
                ask.Text = "Ask";
                action.Visible = false;
                status.Text = "See the tracker result above.";
            }
        }
    }

    private void WithOutlook(Action operation)
    {
        try { operation(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Outlook", MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    private void ApplyProposal()
    {
        if (proposal == null) return;
        if (proposal.Action == "search")
        {
            outlook.Search(proposal.Query, target);
            selected.Visible = true;
            status.Text = "Select one result in the search window, then click Use selected result.";
            return;
        }
        action.Enabled = false;
        try
        {
            target?.Verify();
            if (proposal.Action == "reply" && target != null) target.OpenReply(proposal.Text);
            else if (proposal.Action == "compose") OutlookChatActions.OpenMessage(proposal);
            action.Visible = false;
            status.Text = "Saved in Drafts. Review and send in Outlook.";
        }
        finally { action.Enabled = true; }
    }
}
