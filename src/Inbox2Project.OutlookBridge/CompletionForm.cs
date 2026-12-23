using System.Diagnostics;
using Inbox2Project.Models;
using Inbox2Project.Services;

namespace Inbox2Project.OutlookBridge;

internal sealed class CompletionForm : Form
{
    public CompletionForm(string message, IReadOnlyList<string> outputPaths, OutlookItemSelection mail, ProjectSelectionResult? project)
    {
        var folder = outputPaths.Count > 0 ? Path.GetDirectoryName(outputPaths[0]) : null;
        Text = AppInfo.WindowTitle("Save Complete");
        Width = 540;
        Height = 260;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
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
        if (project == null) return;

        ClientSize = new Size(530, 365);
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
        var output = new TextBox { Left = 28, Top = 360, Width = 470, Height = 175, Multiline = true,
            ScrollBars = ScrollBars.Vertical, Visible = false };
        var copy = new Button { Left = 368, Top = 546, Width = 130, Height = 34, Text = "Copy text", Visible = false };
        var status = new Label { Left = 28, Top = 546, Width = 335, Height = 46, Visible = false };
        Controls.AddRange([include, source, browse, notice, summary, reply, cancel, output, copy, status]);
        CancellationTokenSource? active = null;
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

        async Task GenerateAsync(bool draft)
        {
            if (active != null) return;
            if (output.Modified && MessageBox.Show(this, "Replace your edited text?", "ChatGPT",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            using var request = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            active = request;
            ClientSize = new Size(530, 600);
            CenterToScreen();
            models.Visible = false;
            status.Visible = cancel.Visible = true;
            status.Text = draft ? "Drafting reply…" : "Summarizing…";
            summary.Enabled = reply.Enabled = browse.Enabled = include.Enabled = copy.Enabled = false;
            output.ReadOnly = true;
            try
            {
                var text = await EmailAssistant.GenerateAsync(mail, project, include.Checked ? source.Text : null, draft, request.Token);
                if (IsDisposed || request.IsCancellationRequested) return;
                output.Text = text.ReplaceLineEndings();
                output.Modified = false;
                output.Visible = copy.Visible = true;
                status.Text = draft ? "Draft only — review before sending." : "Summary";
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
                }
            }
        }
    }
}
