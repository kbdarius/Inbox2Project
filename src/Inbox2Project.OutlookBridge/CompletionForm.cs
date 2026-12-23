using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Inbox2Project.Models;
using Inbox2Project.Services;

namespace Inbox2Project.OutlookBridge;

internal sealed record OutlookReplyTarget(string EntryId, string StoreId)
{
    internal static string PrependHtml(string html, string text)
    {
        var body = Regex.Match(html, @"<body\b[^>]*>", RegexOptions.IgnoreCase);
        var safe = WebUtility.HtmlEncode(text).ReplaceLineEndings("<br>");
        return html.Insert(body.Success ? body.Index + body.Length : 0, $"<div>{safe}</div><br>");
    }

    public void SaveReply(string text)
    {
        // Reopen on this STA, never reuse the export thread's COM objects or current selection.
        var objects = new Stack<object>();
        dynamic Track(object value) { objects.Push(value); return value; }
        try
        {
            var type = Type.GetTypeFromProgID("Outlook.Application")
                ?? throw new InvalidOperationException("Classic Outlook is unavailable.");
            dynamic app = Track(Activator.CreateInstance(type)!);
            dynamic session = Track(app.Session);
            dynamic original = Track(session.GetItemFromID(EntryId, StoreId));
            dynamic draft = Track(original.Reply());
            string quoted = draft.Body ?? "";
            string body = original.Body ?? "";
            // Outlook may be configured not to include prior messages.
            var firstLine = body.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();
            if (firstLine != null && !quoted.Contains(firstLine[..Math.Min(60, firstLine.Length)], StringComparison.OrdinalIgnoreCase))
                text += $"\r\n\r\n----- Original Message -----\r\nFrom: {original.SenderName}\r\n" +
                        $"Sent: {original.SentOn}\r\nSubject: {original.Subject}\r\n\r\n{body}";
            switch ((int)draft.BodyFormat)
            {
                case 2: // olFormatHTML: keep Outlook's signature, quoted HTML and inline images.
                    draft.HTMLBody = PrependHtml((string)draft.HTMLBody, text);
                    break;
                case 3: // olFormatRichText
                    dynamic inspector = Track(draft.GetInspector);
                    dynamic editor = Track(inspector.WordEditor);
                    dynamic insertion = Track(editor.Range(0, 0));
                    insertion.InsertBefore(text.ReplaceLineEndings("\r") + "\r\r");
                    break;
                default:
                    draft.Body = text.ReplaceLineEndings() + "\r\n\r\n" + quoted;
                    break;
            }
            draft.Save();
        }
        finally
        {
            foreach (var value in objects)
                if (Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }
    }
}

internal sealed class CompletionForm : Form
{
    public CompletionForm(string message, IReadOnlyList<string> outputPaths, OutlookItemSelection mail,
        ProjectSelectionResult? project, OutlookReplyTarget? target = null)
    {
        var folder = outputPaths.Count > 0 ? Path.GetDirectoryName(outputPaths[0]) : null;
        Text = AppInfo.WindowTitle("Save Complete");
        Width = 540;
        Height = 260;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = Size;
        Font = new System.Drawing.Font("Segoe UI", 9F);

        Controls.Add(new Label { Left = 28, Top = 24, Width = 470, Height = 30, Text = "Saved successfully", Font = new System.Drawing.Font(Font.FontFamily, 14F, System.Drawing.FontStyle.Bold), ForeColor = System.Drawing.Color.FromArgb(30, 110, 70) });
        Controls.Add(new Label { Left = 28, Top = 68, Width = 470, Height = 42, Text = message });
        var pathLink = new LinkLabel { Left = 28, Top = 116, Width = 470, Height = 42, Text = folder ?? "Saved folder unavailable", AutoEllipsis = true, Enabled = folder is not null };
        pathLink.LinkClicked += (_, _) =>
        {
            if (folder is not null) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        };
        var openButton = new Button { Left = 278, Top = 174, Width = 130, Height = 34, Text = "Open folder", Enabled = folder is not null };
        openButton.Click += (_, _) => { if (folder is not null) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true }); };
        var doneButton = new Button { Left = 418, Top = 174, Width = 80, Height = 34, Text = "Done", DialogResult = DialogResult.OK };
        Controls.Add(pathLink);
        Controls.Add(openButton);
        Controls.Add(doneButton);
        AcceptButton = doneButton;
        CancelButton = doneButton;
        foreach (Control control in Controls)
            control.Anchor = AnchorStyles.Top | AnchorStyles.Right |
                (control is Label ? AnchorStyles.Left : AnchorStyles.None);
        if (project == null) return;

        ClientSize = new Size(530, 365);
        MinimumSize = Size;
        var include = new CheckBox { Left = 28, Top = 229, Width = 115, Text = "Use context" };
        var source = new TextBox { Left = 145, Top = 229, Width = 260, ReadOnly = true, PlaceholderText = "Email only" };
        var browse = new Button { Left = 410, Top = 226, Width = 88, Height = 28, Text = "Browse…" };
        var notice = new Label { Left = 28, Top = 264, Width = 470, Height = 42,
            Text = "ChatGPT via Codex uses the email text and checked context file. No attachments. Replies are drafts only." };
        var summary = new Button { Left = 28, Top = 312, Width = 145, Height = 34, Text = "Summarize" };
        var reply = new Button { Left = 183, Top = 312, Width = 145, Height = 34, Text = "Draft reply" };
        var models = new Button { Left = 338, Top = 312, Width = 160, Height = 34, Text = "ChatGPT model..." };
        models.Click += (_, _) =>
        {
            using var picker = new SubscriptionModelForm();
            picker.ShowDialog(this);
        };
        Controls.Add(models);
        var cancel = new Button { Left = 338, Top = 312, Width = 160, Height = 34, Text = "Stop", Visible = false };
        var output = new TextBox { Left = 28, Top = 360, Width = 470, Height = 175, Multiline = true, AcceptsReturn = true,
            ScrollBars = ScrollBars.Vertical, Visible = false };
        var revise = new Button { Width = 140, Height = 34, Text = "Revise with AI...", Visible = false };
        var copy = new Button { Width = 115, Height = 34, Text = "Copy text", Visible = false };
        var outlook = new Button { Width = 170, Height = 34, Text = "Add to Outlook", Visible = false };
        var status = new Label { Height = 36, Visible = false };
        Controls.AddRange([include, source, browse, notice, summary, reply, cancel, output, copy, status, revise, outlook]);
        source.Anchor = notice.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        browse.Anchor = models.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        void LayoutResponse()
        {
            int bottom = ClientSize.Height - revise.Height - 15, right = notice.Right;
            status.SetBounds(notice.Left, bottom - status.Height - 4, notice.Width, status.Height);
            int top = summary.Bottom + 14;
            output.SetBounds(notice.Left, top, notice.Width, Math.Max(1, status.Top - top - 5));
            revise.Location = new Point(notice.Left, bottom);
            outlook.Location = new Point(right - outlook.Width, bottom);
            copy.Location = new Point(outlook.Left - copy.Width - 10, bottom);
        }
        ClientSizeChanged += (_, _) => LayoutResponse();
        bool isReply = false, saved = false, saving = false, expanded = false;
        CancellationTokenSource? active = null;
        void UpdateActions()
        {
            bool ready = active == null && !saving && !string.IsNullOrWhiteSpace(output.Text);
            revise.Enabled = copy.Enabled = ready;
            outlook.Visible = isReply;
            outlook.Enabled = ready && isReply && target != null && !saved;
        }
        output.TextChanged += (_, _) => UpdateActions();
        outlook.Click += (_, _) =>
        {
            if (!outlook.Enabled || target == null) return;
            saving = true;
            UpdateActions();
            try
            {
                target.SaveReply(output.Text);
                saved = true;
                status.Text = "Reply saved in Outlook Drafts. Nothing was sent.";
            }
            catch (Exception error)
            {
                status.Text = "Could not confirm the draft. Check Outlook Drafts before retrying.";
                MessageBox.Show(this, status.Text + "\n\n" + error.Message, "Outlook reply",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { saving = false; UpdateActions(); }
        };
        revise.Click += async (_, _) =>
        {
            using var dialog = new Form { Text = "Revise with AI", ClientSize = new Size(460, 202),
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false };
            dialog.MinimumSize = dialog.Size;
            var instructions = new TextBox { Multiline = true, AcceptsReturn = true,
                Bounds = new Rectangle(14, 38, 432, 108), ScrollBars = ScrollBars.Vertical,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                PlaceholderText = "For example: Make this warmer and ask for a date." };
            var apply = new Button { Text = "Revise", DialogResult = DialogResult.OK, Enabled = false,
                Bounds = new Rectangle(242, 157, 98, 32), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            var back = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel,
                Bounds = new Rectangle(348, 157, 98, 32), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            dialog.Controls.AddRange([instructions, apply, back,
                new Label { Left = 14, Top = 12, AutoSize = true, Text = "How should AI change the current text?" }]);
            dialog.CancelButton = back;
            instructions.TextChanged += (_, _) => apply.Enabled = !string.IsNullOrWhiteSpace(instructions.Text);
            if (dialog.ShowDialog(this) == DialogResult.OK)
                await GenerateAsync(isReply, instructions.Text.Trim());
        };
        void SelectContext(string? path)
        {
            source.Text = path ?? "";
            source.SelectionStart = source.TextLength;
            source.ScrollToCaret();
            include.Enabled = include.Checked = path != null;
        }
        try { SelectContext(EmailAssistant.FindContext(project.ProjectPath)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SelectContext(null);
            source.PlaceholderText = "Context unavailable — browse or skip";
        }
        browse.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { InitialDirectory = project.ProjectPath,
                Filter = "Project context|*.yaml;*.yml;*.md;*.txt;*.json" };
            if (picker.ShowDialog(this) == DialogResult.OK) SelectContext(picker.FileName);
        };
        cancel.Click += (_, _) => active?.Cancel();
        FormClosing += (_, _) => active?.Cancel();
        summary.Click += async (_, _) => await GenerateAsync(false);
        reply.Click += async (_, _) => await GenerateAsync(true);
        copy.Click += (_, _) =>
        {
            if (output.TextLength == 0) return;
            try { Clipboard.SetText(output.Text); status.Text = "Copied."; }
            catch (System.Runtime.InteropServices.ExternalException) { output.SelectAll(); output.Focus(); status.Text = "Press Ctrl+C to copy."; }
        };

        async Task GenerateAsync(bool draft, string? feedback = null)
        {
            if (active != null) return;
            if (feedback == null && output.Modified && MessageBox.Show(this, "Replace your edited text?", "ChatGPT",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            using var request = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            active = request;
            UpdateActions();
            if (!expanded)
            {
                expanded = true;
                var area = Screen.FromControl(this).WorkingArea;
                MinimumSize = SizeFromClientSize(new Size(530, 530));
                if (WindowState == FormWindowState.Normal)
                {
                    ClientSize = new Size(ClientSize.Width, Math.Max(ClientSize.Height, Math.Min(630, area.Height - 60)));
                    Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
                }
                LayoutResponse();
            }
            models.Visible = false;
            status.Visible = cancel.Visible = true;
            status.Text = feedback != null ? "Revising…" : draft ? "Drafting reply…" : "Summarizing…";
            summary.Enabled = reply.Enabled = browse.Enabled = include.Enabled = copy.Enabled = false;
            output.ReadOnly = true;
            try
            {
                var text = await EmailAssistant.GenerateAsync(mail, project, include.Checked ? source.Text : null,
                    draft, request.Token, feedback == null ? null : output.Text, feedback);
                if (IsDisposed || request.IsCancellationRequested) return;
                output.Text = text.ReplaceLineEndings();
                output.Modified = false;
                isReply = draft;
                saved = false;
                output.Visible = copy.Visible = revise.Visible = true;
                status.Text = !draft ? "Summary" : target == null ? "Original unavailable. Use Copy text."
                    : "Draft only. Outlook will include the original email.";
            }
            catch (Exception error)
            {
                if (IsDisposed || !Visible) return;
                status.Text = "Email saved. No new text generated.";
                if (!request.IsCancellationRequested)
                    MessageBox.Show(this, error.Message, "ChatGPT assistance", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                active = null;
                if (!IsDisposed)
                {
                    if (request.IsCancellationRequested) status.Text = "Stopped or timed out. Email remains saved.";
                    models.Visible = true;
                    cancel.Visible = output.ReadOnly = false;
                    summary.Enabled = reply.Enabled = browse.Enabled = copy.Enabled = true;
                    include.Enabled = source.TextLength > 0;
                    UpdateActions();
                }
            }
        }
    }
}
