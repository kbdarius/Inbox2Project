using System.Runtime.InteropServices;
using Inbox2Project.Models;

namespace Inbox2Project.OutlookBridge;

// All Outlook objects stay on the chat window's STA. Keep the search window, not the active selection.
internal sealed class OutlookChatActions : IDisposable
{
    private object? searchWindow;

    private static dynamic Outlook()
    {
        var type = Type.GetTypeFromProgID("Outlook.Application")
            ?? throw new InvalidOperationException("Classic Outlook is unavailable.");
        return Activator.CreateInstance(type)!;
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }

    public void Search(string query, OutlookReplyTarget? target)
    {
        if (string.IsNullOrWhiteSpace(query)) throw new InvalidOperationException("Enter a more specific search.");
        dynamic app = Outlook();
        dynamic? session = null, store = null, inbox = null, explorer = null;
        try
        {
            session = app.Session;
            store = target == null ? session.DefaultStore : session.GetStoreFromID(target.StoreId);
            inbox = store.GetDefaultFolder(6); // olFolderInbox
            explorer = inbox.GetExplorer();
            explorer.Display();
            explorer.Search(query, 3); // olSearchScopeSubfolders
            Release(searchWindow);
            searchWindow = explorer;
            explorer = null;
        }
        finally
        {
            Release(explorer);
            Release(inbox);
            Release(store);
            Release(session);
            Release(app);
        }
    }

    public (OutlookItemSelection Mail, OutlookReplyTarget Target) ReadSelectedResult()
    {
        dynamic? selection = null, item = null, folder = null;
        try
        {
            dynamic explorer = searchWindow ?? throw new InvalidOperationException("Run a search first.");
            selection = explorer.Selection;
            if (selection.Count != 1) throw new InvalidOperationException("Select one email in the Outlook search window.");
            item = selection[1];
            if ((int)item.Class != 43) throw new InvalidOperationException("Select a mail message.");
            folder = item.Parent;
            var target = new OutlookReplyTarget((string)item.EntryID, (string)folder.StoreID);
            var mail = new OutlookItemSelection(OutlookItemType.MailItem, (string?)item.Subject ?? "",
                (string?)item.SenderName ?? "", new DateTimeOffset((DateTime)item.ReceivedTime), "",
                (string?)item.Body ?? "", Array.Empty<AttachmentData>());
            return (mail, target);
        }
        finally
        {
            Release(folder);
            Release(item);
            Release(selection);
        }
    }

    public static void OpenMessage(EmailAssistant.Response message)
    {
        dynamic app = Outlook();
        dynamic? draft = null;
        try
        {
            draft = app.CreateItem(0);
            draft.To = message.To;
            draft.Subject = message.Subject;
            draft.Body = message.Text.ReplaceLineEndings();
            draft.Save();
            draft.Display(false);
        }
        finally
        {
            Release(draft);
            Release(app);
        }
    }

    public void Dispose()
    {
        Release(searchWindow);
        searchWindow = null;
    }
}
