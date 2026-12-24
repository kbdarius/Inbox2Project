using Inbox2Project.Models;
using Inbox2Project.Services;

namespace Inbox2Project.OutlookBridge;

public sealed class BridgeProjectSelectorUi : IProjectSelectorUi
{
    internal ProjectSelectionResult? Selection { get; private set; }
    internal Action<ProjectSelectionResult?>? OpenChat { get; init; }
    private readonly ISettingsService _settingsService;
    private readonly IAiFolderNameService _openAiService;
    private readonly CopilotFolderNameService _copilotService;
    private readonly IPathSafetyService _pathSafetyService;

    public BridgeProjectSelectorUi(
        ISettingsService settingsService,
        IAiFolderNameService openAiService,
        CopilotFolderNameService copilotService)
    {
        _settingsService = settingsService;
        _openAiService = openAiService;
        _copilotService = copilotService;
        _pathSafetyService = new PathSafetyService();
    }

    public async Task<ProjectSelectionResult?> SelectProjectAsync(
        IReadOnlyList<string> projectPaths,
        string? suggestedProjectPath,
        string suggestedBaseName,
        string senderName,
        DateTimeOffset receivedAt,
        CancellationToken cancellationToken = default)
    {
        var settings = await _settingsService.LoadAsync(cancellationToken);
        using var form = new ProjectSelectorForm(
            _settingsService,
            _pathSafetyService,
            projectPaths,
            settings,
            suggestedProjectPath,
            suggestedBaseName,
            senderName,
            receivedAt,
            _openAiService,
            _copilotService);
        form.ChatRequested += OpenChat;
        var result = form.ShowDialog();
        if (result == DialogResult.OK && !string.IsNullOrWhiteSpace(form.SelectedProjectPath))
        {
            return Selection = new ProjectSelectionResult(
                form.SelectedProjectPath!,
                form.SelectedFinalName ?? suggestedBaseName,
                form.SelectedSaveAsMsg,
                form.SelectedSubprojectName);
        }

        return null;
    }
}
