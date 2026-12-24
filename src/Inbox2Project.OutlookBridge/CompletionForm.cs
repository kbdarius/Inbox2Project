using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Inbox2Project.Models;
using Inbox2Project.Services;

namespace Inbox2Project.OutlookBridge;

internal sealed record OutlookReplyTarget(string EntryId, string StoreId, string FolderId, DateTime Modified, bool Inspector = false)
{
    internal static OutlookReplyTarget Capture(dynamic item, dynamic folder, bool inspector = false) =>
        new((string)item.EntryID, (string)folder.StoreID, (string)folder.EntryID,
            (DateTime)item.LastModificationTime, inspector);

    internal void Verify()
    {
        var objects = new Stack<object>();
        dynamic Track(object value) { objects.Push(value); return value; }
        try
        {
            dynamic app = Track(Activator.CreateInstance(Type.GetTypeFromProgID("Outlook.Application")!)!);
            dynamic window = Track(Inspector ? app.ActiveInspector() : app.ActiveExplorer());
            dynamic item;
            if (Inspector) item = Track(window.CurrentItem);
            else
            {
                dynamic selection = Track(window.Selection);
                if (selection.Count != 1) throw new InvalidOperationException("Select the original email.");
                item = Track(selection[1]);
            }
            Check(item, Track(item.Parent));
        }
        finally
        {
            foreach (var value in objects)
                if (Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }
    }

    private void Check(dynamic item, dynamic folder)
    {
        if ((int)item.Class != 43 || !(bool)item.Saved || this != Capture(item, folder, Inspector))
            throw new InvalidOperationException("The email changed or moved. Reopen chat from the original selection.");
    }

    internal static string PrependHtml(string html, string text)
    {
        var body = Regex.Match(html, @"<body\b[^>]*>", RegexOptions.IgnoreCase);
        var safe = WebUtility.HtmlEncode(text).ReplaceLineEndings("<br>");
        return html.Insert(body.Success ? body.Index + body.Length : 0, $"<div>{safe}</div><br>");
    }

    public void OpenReply(string text)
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
            Check(original, Track(original.Parent));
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
            draft.Display(false);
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

        var ai = new Button { Left = 28, Top = 174, Width = 110, Height = 34, Text = "AI",
            BackColor = Color.FromArgb(0, 112, 120), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        EmailChatForm? chat = null;
        ai.Click += (_, _) =>
        {
            if (chat == null || chat.IsDisposed) chat = new EmailChatForm(mail, project, target);
            chat.ShowDialog(this);
        };
        FormClosed += (_, _) => chat?.Dispose();
        ai.Text = "AI Chat";
        ai.Image = ChatIcon.Create(23);
        ai.TextImageRelation = TextImageRelation.ImageBeforeText;
        ai.Disposed += (_, _) => ai.Image?.Dispose();
        Controls.Add(ai);
    }
}
