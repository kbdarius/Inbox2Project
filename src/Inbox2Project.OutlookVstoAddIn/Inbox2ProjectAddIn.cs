using System.Diagnostics;
using System.Runtime.InteropServices;
using Extensibility;
using Office = Microsoft.Office.Core;
using Outlook = Microsoft.Office.Interop.Outlook;

namespace Inbox2Project.OutlookVstoAddIn;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.AutoDispatch)]
[ProgId("Inbox2Project.OutlookVstoAddIn")]
[Guid("8A4E9D90-8DB4-4B70-9F4A-3D5B4BB8C4D1")]
public sealed class Inbox2ProjectAddIn : IDTExtensibility2, Office.IRibbonExtensibility
{
    private const string ExplorerRibbonId = "Microsoft.Outlook.Explorer";

    private const string RibbonTemplate = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<customUI xmlns=""http://schemas.microsoft.com/office/2009/07/customui"">
  <ribbon>
    <tabs>
      <tab idMso=""{0}"">
        <group id=""Inbox2ProjectChatGroup"" label=""Inbox2Project"">
          <button id=""Inbox2ProjectChat"" size=""large"" label=""AI Chat""
                  getImage=""GetChatImage"" onAction=""{1}"" screentip=""Ask about email, search or draft"" />
        </group>
      </tab>
    </tabs>
  </ribbon>
  {2}
</customUI>";

    private const string ContextMenus = @"<contextMenus>
    <contextMenu idMso=""ContextMenuMailItem"">
      <button id=""Inbox2ProjectMailChat"" label=""AI Chat"" getImage=""GetChatImage""
              insertBeforeMso=""Copy"" onAction=""OnChat"" />
      <button id=""Inbox2Project.SaveMailItem""
              label=""Save to Inbox2Project""
              imageMso=""FileSaveAs""
              insertBeforeMso=""Copy""
              onAction=""OnSaveToInbox2Project"" />
    </contextMenu>
    <contextMenu idMso=""ContextMenuMultipleItems"">
      <button id=""Inbox2Project.SaveMultipleItems""
              label=""Save to Inbox2Project""
              imageMso=""FileSaveAs""
              insertBeforeMso=""Copy""
              onAction=""OnSaveToInbox2Project"" />
    </contextMenu>
  </contextMenus>";

    public void OnConnection(object application, ext_ConnectMode connectMode, object addInInstance, ref Array custom) { }
    public void OnStartupComplete(ref Array custom) { }
    public void OnDisconnection(ext_DisconnectMode removeMode, ref Array custom) { }
    public void OnAddInsUpdate(ref Array custom) { }
    public void OnBeginShutdown(ref Array custom) { }

    public string GetCustomUI(string ribbonId)
    {
        if (ribbonId == "Microsoft.Outlook.Mail.Read")
            return string.Format(RibbonTemplate, "TabReadMessage", nameof(OnReadChat), "");
        return string.Equals(ribbonId, ExplorerRibbonId, StringComparison.Ordinal)
            ? string.Format(RibbonTemplate, "TabMail", nameof(OnChat), ContextMenus)
            : string.Empty;
    }

    private static readonly System.Drawing.Bitmap ChatImage = ChatIcon.Create(32);
    public object GetChatImage(Office.IRibbonControl control) => ChatImage;
    public void OnChat(Office.IRibbonControl control) => Launch("--chat");
    public void OnReadChat(Office.IRibbonControl control) => Launch("--read-chat");
    public void OnSaveToInbox2Project(Office.IRibbonControl control) => Launch("");

    private static void Launch(string arguments)
    {
        var addInDirectory = Path.GetDirectoryName(typeof(Inbox2ProjectAddIn).Assembly.Location)
            ?? AppDomain.CurrentDomain.BaseDirectory;
        var bridgePath = Path.Combine(addInDirectory, "Inbox2Project.OutlookBridge.exe");
        if (!File.Exists(bridgePath))
        {
            System.Windows.Forms.MessageBox.Show(
                "The Inbox2Project Outlook bridge is not installed beside the add-in.",
                "Inbox2Project",
                System.Windows.Forms.MessageBoxButtons.OK,
                System.Windows.Forms.MessageBoxIcon.Error);
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = bridgePath,
            Arguments = arguments,
            WorkingDirectory = addInDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        });
    }
}
