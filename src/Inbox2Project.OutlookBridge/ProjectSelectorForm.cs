using Inbox2Project.Models;
using Inbox2Project.Services;
using Button = System.Windows.Forms.Button;
using CheckBox = System.Windows.Forms.CheckBox;
using ComboBox = System.Windows.Forms.ComboBox;
using DialogResult = System.Windows.Forms.DialogResult;
using LinkLabel = System.Windows.Forms.LinkLabel;
using Form = System.Windows.Forms.Form;
using Label = System.Windows.Forms.Label;
using ListBox = System.Windows.Forms.ListBox;
using MessageBox = System.Windows.Forms.MessageBox;
using MessageBoxButtons = System.Windows.Forms.MessageBoxButtons;
using MessageBoxIcon = System.Windows.Forms.MessageBoxIcon;
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;
using SaveFileDialog = System.Windows.Forms.SaveFileDialog;
using TabControl = System.Windows.Forms.TabControl;
using TabPage = System.Windows.Forms.TabPage;
using TextBox = System.Windows.Forms.TextBox;

namespace Inbox2Project.OutlookBridge;

internal sealed class ProjectSelectorForm : Form
{
    private readonly ISettingsService _settingsService;
    private readonly IPathSafetyService _pathSafetyService;
    private readonly List<ProjectOption> _projects;
    private readonly TabControl _tabs;
    private IAiFolderNameService _aiFolderNameService;
    private readonly IAiFolderNameService _openAiService;
    private readonly CopilotFolderNameService _copilotService;

    private readonly ComboBox _projectCombo;
    private readonly ComboBox _subprojectCombo;
    private readonly Label _selectedPathLabel;
    private readonly Button _saveButton;
    private readonly TextBox _finalNameTextBox;
    private readonly CheckBox _includeSenderCheck;
    private readonly string _baseSuggestedName;
    private readonly string _senderName;
    private readonly DateTimeOffset _receivedAt;
    private readonly ComboBox _aiProviderCombo;
    private readonly Label _aiStatusLabel;
    private readonly LinkLabel _aiSetupLink;
    private readonly CheckBox _saveAsMsgCheck;
    private readonly Label _finalNamePreviewLabel;
    private readonly TextBox _projectNameTextBox;
    private readonly TextBox _parentFolderTextBox;
    private readonly Button _addButton;
    private readonly Label _addStatusLabel;
    private readonly ListBox _removeListBox;
    private readonly Label _removeStatusLabel;
    private readonly ComboBox _manageSubprojectMainCombo;
    private readonly ComboBox _manageSubprojectCombo;
    private readonly TextBox _subprojectNameTextBox;
    private readonly Button _addSubprojectButton;
    private readonly Button _removeSubprojectButton;
    private readonly Label _subprojectStatusLabel;
    private readonly System.Windows.Forms.ToolTip _toolTip;
    private string? _editingProjectPath;
    private bool _suppressFinalNameUpdate;

    public ProjectSelectorForm(
        ISettingsService settingsService,
        IPathSafetyService pathSafetyService,
        IReadOnlyList<string> projectPaths,
        SettingsModel settings,
        string? suggestedProjectPath,
        string suggestedBaseName,
        string senderName,
        DateTimeOffset receivedAt,
        IAiFolderNameService openAiService,
        CopilotFolderNameService copilotService)
    {
        _settingsService = settingsService;
        _pathSafetyService = pathSafetyService;
        _openAiService = openAiService;
        _copilotService = copilotService;
        _aiFolderNameService = openAiService;
        _baseSuggestedName = FileNameBaseNameNormalizer.NormalizeEditableBaseName(
            suggestedBaseName,
            "untitled",
            receivedAt,
            _pathSafetyService);
        _senderName = senderName ?? string.Empty;
        _receivedAt = receivedAt;
        _projects = BuildProjectOptions(projectPaths, settings.SavedProjects, settings.LastSelectedProject);

        Text = AppInfo.WindowTitle("Select Project");
        Width = 860;
        Height = 720;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new System.Drawing.Size(860, 400);
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = true;
        MinimizeBox = true;
        AutoScaleMode = AutoScaleMode.Font;
        Font = new System.Drawing.Font("Segoe UI", 9F);
        BackColor = System.Drawing.Color.FromArgb(242, 246, 250);

        _toolTip = new System.Windows.Forms.ToolTip
        {
            AutoPopDelay = 10000,
            InitialDelay = 400,
            ReshowDelay = 100,
            ShowAlways = true,
        };

        _tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new System.Drawing.Point(14, 6),
        };

        var selectTab = new TabPage("Select Project") { BackColor = System.Drawing.Color.FromArgb(238, 243, 248) };
        var addTab = new TabPage("Add Project") { BackColor = System.Drawing.Color.FromArgb(238, 243, 248) };
        var subprojectTab = new TabPage("Manage Subprojects") { BackColor = System.Drawing.Color.FromArgb(238, 243, 248) };

        _projectCombo = new ComboBox
        {
            Left = 24,
            Top = 100,
            Width = 780,
            Height = 30,
            DropDownStyle = ComboBoxStyle.DropDownList,
            DropDownWidth = 780,
            DropDownHeight = 360,
            IntegralHeight = false,
            MaxDropDownItems = 12,
        };
        _projectCombo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _projectCombo.SelectedIndexChanged += (_, _) =>
        {
            UpdatePathLabel();
            PopulateSubprojectChoices(string.Empty);
        };
        _projectCombo.DoubleClick += (_, _) => ConfirmSelection();

        _subprojectCombo = new ComboBox
        {
            Left = 24,
            Top = 162,
            Width = 780,
            Height = 30,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        _subprojectCombo.SelectedIndexChanged += (_, _) => UpdateFinalNamePreview();

        _selectedPathLabel = new Label
        {
            Left = 24,
            Top = 514,
            Width = 780,
            Height = 40,
            AutoSize = false,
            AutoEllipsis = true,
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
            BackColor = System.Drawing.Color.White,
            Padding = new System.Windows.Forms.Padding(8, 4, 8, 4),
            TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        _saveButton = new Button
        {
            Left = 584,
            Top = 550,
            Width = 220,
            Height = 40,
            Text = "Save to Selected Project",
            Font = new System.Drawing.Font(Font, System.Drawing.FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            BackColor = System.Drawing.Color.FromArgb(0, 112, 120),
            ForeColor = System.Drawing.Color.White,
            UseVisualStyleBackColor = false,
        };
        _saveButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _saveButton.Click += (_, _) => ConfirmSelection();

        _finalNameTextBox = new TextBox
        {
            Left = 24,
            Top = 228,
            Width = 780,
            Height = 30,
            MaxLength = 255,
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
            BackColor = System.Drawing.Color.White,
            Text = _baseSuggestedName,
        };
        _finalNameTextBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _finalNameTextBox.TextChanged += (_, _) => UpdateFinalNamePreview();
        _finalNameTextBox.Leave += (_, _) => NormalizeAndPreviewFinalName();

        _finalNamePreviewLabel = new Label
        {
            Left = 24,
            Top = 266,
            Width = 780,
            Height = 54,
            ForeColor = System.Drawing.Color.DimGray,
            Text = string.Empty,
            AutoSize = false,
            AutoEllipsis = false,
            UseCompatibleTextRendering = true,
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
            BackColor = System.Drawing.Color.White,
            Padding = new System.Windows.Forms.Padding(8, 5, 8, 5),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        _includeSenderCheck = new CheckBox
        {
            Left = 24,
            Top = 330,
            Width = 780,
            Text = "Include sender name in file name (sender_subject)",
            Enabled = !string.IsNullOrWhiteSpace(_senderName),
            Checked = !string.IsNullOrWhiteSpace(_senderName),
        };
        _includeSenderCheck.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _includeSenderCheck.CheckedChanged += (_, _) => ApplySenderNameToggle();

        _aiProviderCombo = new ComboBox
        {
            Left = 24,
            Top = 362,
            Width = 780,
            DropDownStyle = ComboBoxStyle.DropDownList,
        };
        _aiProviderCombo.Items.Add("No AI naming");
        _aiProviderCombo.Items.Add("ChatGPT subscription (via Codex)");
        _aiProviderCombo.Items.Add("GitHub Copilot (uses your plan's AI credits)");
        _aiProviderCombo.SelectedIndex = settings.AiProvider switch
        {
            AiNamingProvider.OpenAi => 1,
            AiNamingProvider.Copilot => 2,
            _ => 0,
        };
        _aiProviderCombo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _aiProviderCombo.SelectedIndexChanged += async (_, _) => await UpdateAiOptionAsync();

        _aiStatusLabel = new Label
        {
            Left = 24,
            Top = 394,
            Width = 780,
            Height = 42,
            Text = "Checking AI setup...",
            AutoSize = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        _aiSetupLink = new LinkLabel
        {
            Left = 24,
            Top = 438,
            Width = 780,
            Height = 28,
            Text = "Set up AI naming",
            Visible = false,
        };
        _aiSetupLink.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _aiSetupLink.Links.Add(0, _aiSetupLink.Text.Length);
        _aiSetupLink.LinkClicked += async (_, _) =>
        {
            if (_aiProviderCombo.SelectedIndex == 2)
            {
                using var form = new CopilotSetupForm(_copilotService);
                form.ShowDialog(this);
                _copilotService.ClearLastSuggestionError();
            }
            else
            {
                using var form = new SubscriptionModelForm();
                form.ShowDialog(this);
            }

            await UpdateAiStatusAsync();
        };

        _saveAsMsgCheck = new CheckBox
        {
            Left = 24,
            Top = 470,
            Width = 780,
            Height = 24,
            Text = "Save email as Outlook message (.msg) to preserve formatting, images, and tables",
        };
        _saveAsMsgCheck.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _saveAsMsgCheck.CheckedChanged += (_, _) => UpdateFinalNamePreview();

        selectTab.Controls.Add(new Label
        {
            Left = 24,
            Top = 12,
            Width = 780,
            Height = 28,
            Text = "Save this email to a project",
            Font = new System.Drawing.Font(Font, System.Drawing.FontStyle.Bold),
            BackColor = System.Drawing.Color.FromArgb(32, 99, 155),
            ForeColor = System.Drawing.Color.White,
            Padding = new System.Windows.Forms.Padding(10, 4, 0, 0),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        });
        selectTab.Controls.Add(new Label
        {
            Left = 24,
            Top = 46,
            Width = 780,
            Height = 22,
            Text = "Choose a destination, review the file name, then save.",
            ForeColor = System.Drawing.Color.DimGray,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        });
        selectTab.Controls.Add(new Label { Left = 24, Top = 78, Width = 400, Text = "Main project destination:" });
        selectTab.Controls.Add(_projectCombo);
        selectTab.Controls.Add(new Label { Left = 24, Top = 140, Width = 500, Text = "Subproject (optional):" });
        selectTab.Controls.Add(_subprojectCombo);
        selectTab.Controls.Add(new Label { Left = 24, Top = 206, Width = 500, Text = "File name (before date prefix and extension):" });
        selectTab.Controls.Add(_finalNameTextBox);
        selectTab.Controls.Add(_finalNamePreviewLabel);
        selectTab.Controls.Add(_includeSenderCheck);
        selectTab.Controls.Add(_aiProviderCombo);
        selectTab.Controls.Add(_aiStatusLabel);
        selectTab.Controls.Add(_aiSetupLink);
        selectTab.Controls.Add(_saveAsMsgCheck);
        selectTab.Controls.Add(_selectedPathLabel);
        var selectTipLabel = new Label
        {
            Left = 24,
            Top = 574,
            Width = 780,
            Height = 28,
            Text = "Tip: add a new project on the Add Project tab first, then return here to select it.",
            AutoSize = false,
            ForeColor = System.Drawing.Color.DimGray,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        selectTab.Controls.Add(selectTipLabel);
        selectTab.Controls.Add(_saveButton);

        _parentFolderTextBox = new TextBox
        {
            Left = 24,
            Top = 94,
            Width = 780,
            Height = 30,
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
            BackColor = System.Drawing.Color.White,
        };
        _parentFolderTextBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _parentFolderTextBox.TextChanged += (_, _) => UpdateLocationAndNicknameState();

        _projectNameTextBox = new TextBox
        {
            Left = 24,
            Top = 158,
            Width = 780,
            Height = 30,
            MaxLength = 255,
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
            BackColor = System.Drawing.Color.White,
            Enabled = false,
        };
        _projectNameTextBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _projectNameTextBox.TextChanged += (_, _) => UpdateAddButtonState();

        _addButton = new Button
        {
            Left = 624,
            Top = 246,
            Width = 180,
            Height = 40,
            Text = "Add Project",
            FlatStyle = FlatStyle.Flat,
            BackColor = System.Drawing.Color.FromArgb(0, 112, 120),
            ForeColor = System.Drawing.Color.White,
            UseVisualStyleBackColor = false,
        };
        _addButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _addButton.Click += async (_, _) => await AddProjectAsync();

        _addStatusLabel = new Label
        {
            Left = 24,
            Top = 294,
            Width = 780,
            Height = 32,
            ForeColor = System.Drawing.Color.DarkGreen,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        addTab.Controls.Add(new Label
        {
            Left = 24,
            Top = 12,
            Width = 780,
            Height = 28,
            Text = "Add or edit a project",
            Font = new System.Drawing.Font(Font, System.Drawing.FontStyle.Bold),
            BackColor = System.Drawing.Color.FromArgb(32, 99, 155),
            ForeColor = System.Drawing.Color.White,
            Padding = new System.Windows.Forms.Padding(10, 4, 0, 0),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        });
        addTab.Controls.Add(new Label { Left = 24, Top = 72, Width = 500, Text = "Destination folder (must already exist):" });
        addTab.Controls.Add(_parentFolderTextBox);
        addTab.Controls.Add(new Label { Left = 24, Top = 136, Width = 260, Text = "Project nickname (optional):" });
        addTab.Controls.Add(_projectNameTextBox);
        addTab.Controls.Add(new Label
        {
            Left = 24,
            Top = 198,
            Width = 780,
            Height = 40,
            Text = "Files are saved directly to this location. The nickname is suggested from the folder name.",
            AutoSize = false,
            ForeColor = System.Drawing.Color.DimGray,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        });
        addTab.Controls.Add(_addButton);
        addTab.Controls.Add(_addStatusLabel);

        // ── Manage tab ──────────────────────────────────────────────
        var manageTab = new TabPage("Manage Projects") { BackColor = System.Drawing.Color.FromArgb(238, 243, 248) };

        _removeListBox = new ListBox
        {
            Left = 24,
            Top = 52,
            Width = 780,
            Height = 190,
            SelectionMode = SelectionMode.One,
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
            BackColor = System.Drawing.Color.White,
        };
        _removeListBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var removeButton = new Button
        {
            Left = 624,
            Top = 270,
            Width = 180,
            Height = 40,
            Text = "Remove Selected",
            FlatStyle = FlatStyle.Flat,
            BackColor = System.Drawing.Color.FromArgb(0, 112, 120),
            ForeColor = System.Drawing.Color.White,
            UseVisualStyleBackColor = false,
        };
        removeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        removeButton.Click += async (_, _) => await RemoveProjectAsync();

        var editButton = new Button
        {
            Left = 468,
            Top = 270,
            Width = 140,
            Height = 40,
            Text = "Edit Selected",
            FlatStyle = FlatStyle.Flat,
            BackColor = System.Drawing.Color.FromArgb(232, 239, 246),
            ForeColor = System.Drawing.Color.FromArgb(35, 58, 80),
        };
        editButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        editButton.Click += (_, _) => BeginEditProject();

        _removeStatusLabel = new Label
        {
            Left = 24,
            Top = 320,
            Width = 780,
            Height = 32,
            ForeColor = System.Drawing.Color.DarkGreen,
            AutoSize = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        manageTab.Controls.Add(new Label
        {
            Left = 24,
            Top = 12,
            Width = 780,
            Height = 28,
            Text = "Manage saved projects",
            Font = new System.Drawing.Font(Font, System.Drawing.FontStyle.Bold),
            BackColor = System.Drawing.Color.FromArgb(32, 99, 155),
            ForeColor = System.Drawing.Color.White,
            Padding = new System.Windows.Forms.Padding(10, 4, 0, 0),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        });
        manageTab.Controls.Add(_removeListBox);
        var manageHintLabel = new Label { Left = 24, Top = 244, Width = 300, Height = 24, Text = "Removing a project keeps all files on disk.", ForeColor = System.Drawing.Color.DimGray };
        manageTab.Controls.Add(manageHintLabel);
        manageTab.Controls.Add(removeButton);
        manageTab.Controls.Add(editButton);
        manageTab.Controls.Add(_removeStatusLabel);

        _manageSubprojectMainCombo = new ComboBox
        {
            Left = 24,
            Top = 96,
            Width = 780,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        _manageSubprojectMainCombo.SelectedIndexChanged += (_, _) => PopulateManageSubprojectList();

        _manageSubprojectCombo = new ComboBox
        {
            Left = 24,
            Top = 166,
            Width = 780,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        _manageSubprojectCombo.SelectedIndexChanged += (_, _) => UpdateSubprojectButtons();

        _subprojectNameTextBox = new TextBox
        {
            Left = 24,
            Top = 246,
            Width = 780,
            MaxLength = 255,
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
            BackColor = System.Drawing.Color.White,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        _subprojectNameTextBox.TextChanged += (_, _) => UpdateSubprojectButtons();

        _addSubprojectButton = new Button
        {
            Left = 624,
            Top = 314,
            Width = 180,
            Height = 40,
            Text = "Add Subproject",
            FlatStyle = FlatStyle.Flat,
            BackColor = System.Drawing.Color.FromArgb(0, 112, 120),
            ForeColor = System.Drawing.Color.White,
            UseVisualStyleBackColor = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        _addSubprojectButton.Click += async (_, _) => await AddSubprojectAsync();

        _removeSubprojectButton = new Button
        {
            Left = 432,
            Top = 314,
            Width = 180,
            Height = 40,
            Text = "Remove Selected",
            FlatStyle = FlatStyle.Flat,
            BackColor = System.Drawing.Color.FromArgb(232, 239, 246),
            ForeColor = System.Drawing.Color.FromArgb(35, 58, 80),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        _removeSubprojectButton.Click += async (_, _) => await RemoveSubprojectAsync();

        _subprojectStatusLabel = new Label
        {
            Left = 24,
            Top = 370,
            Width = 780,
            Height = 36,
            ForeColor = System.Drawing.Color.DarkGreen,
            AutoSize = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        subprojectTab.Controls.Add(new Label
        {
            Left = 24,
            Top = 12,
            Width = 780,
            Height = 28,
            Text = "Manage project subnames",
            Font = new System.Drawing.Font(Font, System.Drawing.FontStyle.Bold),
            BackColor = System.Drawing.Color.FromArgb(32, 99, 155),
            ForeColor = System.Drawing.Color.White,
            Padding = new System.Windows.Forms.Padding(10, 4, 0, 0),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        });
        subprojectTab.Controls.Add(new Label { Left = 24, Top = 68, Width = 600, Text = "Main project:" });
        subprojectTab.Controls.Add(_manageSubprojectMainCombo);
        subprojectTab.Controls.Add(new Label { Left = 24, Top = 138, Width = 600, Text = "Existing subprojects:" });
        subprojectTab.Controls.Add(_manageSubprojectCombo);
        subprojectTab.Controls.Add(new Label { Left = 24, Top = 218, Width = 600, Text = "Add a subproject name (no folder required):" });
        subprojectTab.Controls.Add(_subprojectNameTextBox);
        subprojectTab.Controls.Add(_addSubprojectButton);
        subprojectTab.Controls.Add(_removeSubprojectButton);
        subprojectTab.Controls.Add(_subprojectStatusLabel);

        var selectActionsPanel = new System.Windows.Forms.Panel
        {
            Dock = DockStyle.Bottom,
            Height = 72,
            BackColor = System.Drawing.Color.FromArgb(236, 244, 249),
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
        };
        selectTab.Controls.Add(selectActionsPanel);
        selectActionsPanel.Controls.Add(selectTipLabel);
        selectActionsPanel.Controls.Add(_saveButton);
        selectTipLabel.Left = 16;
        selectTipLabel.Top = 22;
        _saveButton.Top = 14;

        var addActionsPanel = new System.Windows.Forms.Panel
        {
            Dock = DockStyle.Bottom,
            Height = 72,
            BackColor = System.Drawing.Color.FromArgb(236, 244, 249),
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
        };
        addTab.Controls.Add(addActionsPanel);
        addActionsPanel.Controls.Add(_addStatusLabel);
        addActionsPanel.Controls.Add(_addButton);
        _addStatusLabel.Left = 16;
        _addStatusLabel.Top = 20;
        _addButton.Top = 14;

        var manageActionsPanel = new System.Windows.Forms.Panel
        {
            Dock = DockStyle.Bottom,
            Height = 96,
            BackColor = System.Drawing.Color.FromArgb(236, 244, 249),
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
        };
        manageTab.Controls.Add(manageActionsPanel);
        manageActionsPanel.Controls.Add(manageHintLabel);
        manageActionsPanel.Controls.Add(editButton);
        manageActionsPanel.Controls.Add(removeButton);
        manageActionsPanel.Controls.Add(_removeStatusLabel);
        manageHintLabel.Left = 16;
        manageHintLabel.Top = 18;
        editButton.Top = 12;
        removeButton.Top = 12;
        _removeStatusLabel.Left = 16;
        _removeStatusLabel.Top = 58;

        var subprojectActionsPanel = new System.Windows.Forms.Panel
        {
            Dock = DockStyle.Bottom,
            Height = 72,
            BackColor = System.Drawing.Color.FromArgb(236, 244, 249),
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
        };
        subprojectTab.Controls.Add(subprojectActionsPanel);
        subprojectActionsPanel.Controls.Add(_subprojectStatusLabel);
        subprojectActionsPanel.Controls.Add(_addSubprojectButton);
        subprojectActionsPanel.Controls.Add(_removeSubprojectButton);
        _subprojectStatusLabel.Left = 16;
        _subprojectStatusLabel.Top = 20;
        _addSubprojectButton.Top = 14;
        _removeSubprojectButton.Top = 14;

        void LayoutActionPanels()
        {
            _saveButton.Left = Math.Max(16, selectActionsPanel.ClientSize.Width - 16 - _saveButton.Width);
            selectTipLabel.Width = Math.Max(160, _saveButton.Left - 32);

            _addButton.Left = Math.Max(16, addActionsPanel.ClientSize.Width - 16 - _addButton.Width);
            _addStatusLabel.Width = Math.Max(160, _addButton.Left - 32);

            removeButton.Left = Math.Max(16, manageActionsPanel.ClientSize.Width - 16 - removeButton.Width);
            editButton.Left = Math.Max(16, removeButton.Left - 12 - editButton.Width);
            manageHintLabel.Width = Math.Max(160, editButton.Left - 32);
            _removeStatusLabel.Width = Math.Max(160, manageActionsPanel.ClientSize.Width - 32);

            _addSubprojectButton.Left = Math.Max(16, subprojectActionsPanel.ClientSize.Width - 16 - _addSubprojectButton.Width);
            _removeSubprojectButton.Left = Math.Max(16, _addSubprojectButton.Left - 12 - _removeSubprojectButton.Width);
            _subprojectStatusLabel.Width = Math.Max(160, _removeSubprojectButton.Left - 32);
        }

        selectActionsPanel.Resize += (_, _) => LayoutActionPanels();
        addActionsPanel.Resize += (_, _) => LayoutActionPanels();
        manageActionsPanel.Resize += (_, _) => LayoutActionPanels();
        subprojectActionsPanel.Resize += (_, _) => LayoutActionPanels();

        _tabs.Controls.Add(selectTab);
        _tabs.Controls.Add(addTab);
        _tabs.Controls.Add(manageTab);
        _tabs.Controls.Add(subprojectTab);
        Controls.Add(_tabs);
        var chatButton = new Button
        {
            Text = " AI Chat", Image = ChatIcon.Create(21), TextImageRelation = TextImageRelation.ImageBeforeText,
            Width = 112, Height = 28, Top = 1, Left = ClientSize.Width - 120,
            Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = Color.White,
            ForeColor = Color.FromArgb(21, 61, 105), FlatStyle = FlatStyle.Flat
        };
        chatButton.FlatAppearance.BorderSize = 0;
        chatButton.Disposed += (_, _) => chatButton.Image?.Dispose();
        chatButton.Click += (_, _) => ChatRequested?.Invoke(_projectCombo.SelectedItem is ProjectOption option
            ? new ProjectSelectionResult(option.Path, _finalNameTextBox.Text, _saveAsMsgCheck.Checked,
                (_subprojectCombo.SelectedItem as SubprojectOption)?.Name)
            : null);
        Controls.Add(chatButton);
        chatButton.BringToFront();

        PopulateProjects(suggestedProjectPath);
        PopulateRemoveList(settings.SavedProjects);
        PopulateManageSubprojectProjects();
        PopulateSubprojectChoices();
        UpdateAddButtonState();
        ApplySenderNameToggle();
        NormalizeAndPreviewFinalName();
        selectTab.Resize += (_, _) => FitWideControls(selectTab);
        addTab.Resize += (_, _) => FitWideControls(addTab);
        manageTab.Resize += (_, _) => FitWideControls(manageTab);
        subprojectTab.Resize += (_, _) => FitWideControls(subprojectTab);
        _tabs.SelectedIndexChanged += (_, _) => ResizeForSelectedTab();
        Load += async (_, _) =>
        {
            ResizeForSelectedTab();
            FitWideControls(selectTab);
            FitWideControls(addTab);
            FitWideControls(manageTab);
            FitWideControls(subprojectTab);
            LayoutActionPanels();
            await UpdateAiStatusAsync();
        };

        _toolTip.SetToolTip(_projectCombo, "Select the main project EMAILS archive.");
        _toolTip.SetToolTip(_subprojectCombo, "Optionally include a subproject identifier in the saved name.");
        _toolTip.SetToolTip(_finalNameTextBox, "Use letters, numbers, spaces, underscores, periods, and dashes. Maximum 255 characters.");
        _toolTip.SetToolTip(_finalNamePreviewLabel, "The complete file name that will be created.");
        _toolTip.SetToolTip(_parentFolderTextBox, "Enter an existing folder path.");
        _toolTip.SetToolTip(_projectNameTextBox, "Optional display name used in the project list.");
        _toolTip.SetToolTip(_subprojectNameTextBox, "Subproject names are labels only; no folder is created.");
    }

    public string? SelectedProjectPath { get; private set; }

    public string? SelectedFinalName { get; private set; }

    public bool SelectedSaveAsMsg { get; private set; }

    public string? SelectedSubprojectName { get; private set; }
    internal event Action<ProjectSelectionResult?>? ChatRequested;

    private void ResizeForSelectedTab()
    {
        var desiredClientHeight = _tabs.SelectedIndex switch
        {
            1 => 370,
            2 => 400,
            3 => 480,
            _ => 672,
        };

        var windowChromeHeight = Height - ClientSize.Height;
        var desiredWindowHeight = desiredClientHeight + windowChromeHeight;
        MinimumSize = new System.Drawing.Size(860, desiredWindowHeight);
        Height = desiredWindowHeight;
    }

    private static void FitWideControls(TabPage tab)
    {
        var contentWidth = Math.Max(320, tab.ClientSize.Width - 48);
        foreach (System.Windows.Forms.Control control in tab.Controls)
        {
            if (control.Dock != DockStyle.None || control is Button || control.Width < 600)
            {
                continue;
            }

            control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            control.Width = contentWidth;

            if (control is TextBox textBox)
            {
                textBox.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
                textBox.BackColor = System.Drawing.Color.White;
            }
            else if (control is ListBox listBox)
            {
                listBox.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
                listBox.BackColor = System.Drawing.Color.White;
            }
        }
    }

    private static List<ProjectOption> BuildProjectOptions(
        IReadOnlyList<string> projectPaths,
        IReadOnlyList<SavedProjectDefinition> savedProjects,
        string? lastSelectedProject)
    {
        var savedByPath = savedProjects
            .GroupBy(saved => saved.ProjectPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        return projectPaths
            .Concat(savedProjects.Select(saved => saved.ProjectPath))
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path =>
            {
                var displayName = savedByPath.TryGetValue(path, out var saved)
                    ? saved.Name
                    : Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                return new ProjectOption(displayName, path, saved?.Subprojects ?? new List<string>());
            })
            .OrderByDescending(option => string.Equals(option.Path, lastSelectedProject, StringComparison.OrdinalIgnoreCase))
            .ThenBy(option => option.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void PopulateProjects(string? suggestedProjectPath)
    {
        _projectCombo.Items.Clear();
        foreach (var project in _projects)
        {
            _projectCombo.Items.Add(project);
        }

        if (_projects.Count == 0)
        {
            _selectedPathLabel.Text = "Add a valid project before saving.";
            _saveButton.Enabled = false;
            return;
        }

        var itemHeight = Math.Max(_projectCombo.ItemHeight, 1);
        var maxDropDownHeight = Math.Max(itemHeight, Screen.FromControl(this).WorkingArea.Height - 120);
        var visibleItemCount = Math.Max(1, Math.Min(Math.Min(_projects.Count, 100), maxDropDownHeight / itemHeight));
        _projectCombo.MaxDropDownItems = visibleItemCount;
        _projectCombo.DropDownHeight = Math.Min(maxDropDownHeight, visibleItemCount * itemHeight);

        var selected = _projects.FindIndex(project => string.Equals(project.Path, suggestedProjectPath, StringComparison.OrdinalIgnoreCase));
        _projectCombo.SelectedIndex = selected >= 0 ? selected : 0;
        UpdatePathLabel();
        PopulateSubprojectChoices();
    }

    private void PopulateSubprojectChoices(string? selectedSubproject = null)
    {
        if (_subprojectCombo is null)
        {
            return;
        }

        if (selectedSubproject is null && _subprojectCombo.SelectedItem is SubprojectOption previous)
        {
            selectedSubproject = previous.Name;
        }

        _subprojectCombo.Items.Clear();
        _subprojectCombo.Items.Add(new SubprojectOption(string.Empty));
        if (_projectCombo.SelectedItem is ProjectOption project)
        {
            foreach (var name in project.Subprojects ?? new List<string>())
            {
                _subprojectCombo.Items.Add(new SubprojectOption(name));
            }
        }

        var selectedIndex = -1;
        for (var i = 0; i < _subprojectCombo.Items.Count; i++)
        {
            if (_subprojectCombo.Items[i] is SubprojectOption option
                && string.Equals(option.Name, selectedSubproject, StringComparison.OrdinalIgnoreCase))
            {
                selectedIndex = i;
                break;
            }
        }

        _subprojectCombo.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
        UpdateFinalNamePreview();
    }

    private void PopulateManageSubprojectProjects(string? selectedPath = null)
    {
        if (selectedPath is null && _manageSubprojectMainCombo.SelectedItem is ProjectOption previous)
        {
            selectedPath = previous.Path;
        }

        _manageSubprojectMainCombo.Items.Clear();
        foreach (var project in _projects.OrderBy(option => option.Name, StringComparer.OrdinalIgnoreCase))
        {
            _manageSubprojectMainCombo.Items.Add(project);
        }

        var selectedIndex = _projects.FindIndex(project =>
            string.Equals(project.Path, selectedPath, StringComparison.OrdinalIgnoreCase));
        _manageSubprojectMainCombo.SelectedIndex = selectedIndex >= 0 ? selectedIndex : (_projects.Count > 0 ? 0 : -1);
        PopulateManageSubprojectList();
    }

    private void PopulateManageSubprojectList()
    {
        _manageSubprojectCombo.Items.Clear();
        if (_manageSubprojectMainCombo.SelectedItem is ProjectOption project)
        {
            foreach (var name in project.Subprojects ?? new List<string>())
            {
                _manageSubprojectCombo.Items.Add(new SubprojectOption(name));
            }
        }

        if (_manageSubprojectCombo.Items.Count > 0)
        {
            _manageSubprojectCombo.SelectedIndex = 0;
        }

        UpdateSubprojectButtons();
    }

    private void UpdateSubprojectButtons()
    {
        _addSubprojectButton.Enabled = _manageSubprojectMainCombo.SelectedItem is ProjectOption
            && !string.IsNullOrWhiteSpace(_subprojectNameTextBox.Text);
        _removeSubprojectButton.Enabled = _manageSubprojectMainCombo.SelectedItem is ProjectOption
            && _manageSubprojectCombo.SelectedItem is SubprojectOption;
    }

    private async Task UpdateAiStatusAsync()
    {
        var selectedProvider = _aiProviderCombo.SelectedIndex switch
        {
            1 => AiNamingProvider.OpenAi,
            2 => AiNamingProvider.Copilot,
            _ => AiNamingProvider.None,
        };

        if (selectedProvider == AiNamingProvider.None)
        {
            _aiStatusLabel.ForeColor = System.Drawing.Color.DimGray;
            _aiStatusLabel.Text = "AI naming is off.";
            _aiSetupLink.Text = "Choose ChatGPT model for summaries and replies";
            _aiSetupLink.Links.Clear();
            _aiSetupLink.Links.Add(0, _aiSetupLink.Text.Length);
            _aiSetupLink.Visible = true;
            return;
        }

        _aiFolderNameService = selectedProvider == AiNamingProvider.Copilot
            ? _copilotService
            : _openAiService;
        _aiSetupLink.Text = selectedProvider == AiNamingProvider.Copilot
            ? "Check GitHub Copilot sign-in"
            : "Choose ChatGPT subscription model";
        _aiSetupLink.Links.Clear();
        _aiSetupLink.Links.Add(0, _aiSetupLink.Text.Length);

        var setupState = await _aiFolderNameService.GetSetupStateAsync();
        if (IsDisposed || _aiProviderCombo.SelectedIndex != (selectedProvider == AiNamingProvider.Copilot ? 2 : 1)) return;

        if (selectedProvider == AiNamingProvider.Copilot)
        {
            if (!setupState.IsServiceAvailable)
            {
                _aiStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
                _aiStatusLabel.Text = setupState.StatusMessage
                    ?? "The GitHub Copilot runtime could not be started.";
                _aiSetupLink.Visible = true;
                return;
            }

            if (!setupState.IsConfigured)
            {
                _aiStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
                _aiStatusLabel.Text = string.IsNullOrWhiteSpace(setupState.StatusMessage)
                    ? "Sign in to GitHub Copilot CLI to enable AI naming."
                    : setupState.StatusMessage;
                _aiSetupLink.Visible = true;
                return;
            }

            if (!setupState.IsModelAvailable)
            {
                _aiStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
                _aiStatusLabel.Text = setupState.StatusMessage
                    ?? "The signed-in account does not currently have Copilot model access.";
                _aiSetupLink.Visible = true;
                return;
            }

            if (!string.IsNullOrWhiteSpace(setupState.StatusMessage))
            {
                _aiStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
                _aiStatusLabel.Text = setupState.StatusMessage;
                _aiSetupLink.Visible = true;
                return;
            }

            _aiStatusLabel.ForeColor = System.Drawing.Color.DarkGreen;
            _aiStatusLabel.Text = $"GitHub Copilot naming is ready ({_copilotService.ModelName}).";
            _aiSetupLink.Visible = true;
            return;
        }

        _aiStatusLabel.ForeColor = setupState.IsConfigured ? Color.DarkGreen : Color.DarkRed;
        _aiStatusLabel.Text = setupState.StatusMessage;
        _aiSetupLink.Visible = true;
    }

    private async Task UpdateAiOptionAsync()
    {
        var provider = _aiProviderCombo.SelectedIndex switch
        {
            1 => AiNamingProvider.OpenAi,
            2 => AiNamingProvider.Copilot,
            _ => AiNamingProvider.None,
        };
        await _settingsService.SaveAiProviderAsync(provider);
        await UpdateAiStatusAsync();
    }

    private void UpdatePathLabel()
    {
        if (_projectCombo.SelectedItem is not ProjectOption option)
        {
            _selectedPathLabel.Text = "No valid project selected.";
            _saveButton.Enabled = false;
            return;
        }

        _selectedPathLabel.Text = option.Path;
        _toolTip.SetToolTip(_selectedPathLabel, option.Path);
        _saveButton.Enabled = Directory.Exists(option.Path);
        if (!_saveButton.Enabled)
        {
            _selectedPathLabel.Text = $"Folder unavailable. Edit this project on the Manage Projects tab.\r\n{option.Path}";
        }
    }

    private void ApplySenderNameToggle()
    {
        if (string.IsNullOrWhiteSpace(_senderName))
        {
            UpdateFinalNamePreview();
            return;
        }

        var senderToken = _pathSafetyService.SanitizeName(_senderName, "sender");
        var current = FileNameBaseNameNormalizer.NormalizeEditableBaseName(
            _finalNameTextBox.Text,
            _baseSuggestedName,
            _receivedAt,
            _pathSafetyService);
        var subjectPart = current;
        var newPrefix = senderToken + "_";
        var legacySuffix = "_-_" + senderToken;

        if (subjectPart.StartsWith(newPrefix, StringComparison.OrdinalIgnoreCase))
        {
            subjectPart = subjectPart[newPrefix.Length..];
        }
        else if (subjectPart.EndsWith(legacySuffix, StringComparison.OrdinalIgnoreCase))
        {
            subjectPart = subjectPart[..^legacySuffix.Length];
        }

        if (_includeSenderCheck.Checked)
        {
            _finalNameTextBox.Text = string.IsNullOrWhiteSpace(subjectPart)
                ? senderToken
                : senderToken + "_" + subjectPart;
        }
        else
        {
            _finalNameTextBox.Text = subjectPart;
        }

        NormalizeAndPreviewFinalName();
    }

    private void ConfirmSelection()
    {
        if (_projectCombo.SelectedItem is not ProjectOption option)
        {
            return;
        }

        if (!Directory.Exists(option.Path))
        {
            UpdatePathLabel();
            MessageBox.Show(
                this,
                "This project's folder cannot be found. Edit its location on the Manage Projects tab before saving.",
                "Project folder unavailable",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var finalName = FileNameBaseNameNormalizer.NormalizeEditableBaseName(
            _finalNameTextBox.Text,
            _baseSuggestedName,
            _receivedAt,
            _pathSafetyService);
        SelectedFinalName = string.IsNullOrWhiteSpace(finalName) ? _baseSuggestedName : finalName;
        SelectedProjectPath = option.Path;
        SelectedSaveAsMsg = _saveAsMsgCheck.Checked;
        SelectedSubprojectName = (_subprojectCombo.SelectedItem as SubprojectOption)?.Name;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void NormalizeAndPreviewFinalName()
    {
        if (_suppressFinalNameUpdate)
        {
            return;
        }

        _suppressFinalNameUpdate = true;
        try
        {
            var original = _finalNameTextBox.Text;
            var normalized = FileNameBaseNameNormalizer.NormalizeEditableBaseName(
                original,
                _baseSuggestedName,
                _receivedAt,
                _pathSafetyService);
            if (!string.Equals(original, normalized, StringComparison.Ordinal))
            {
                var caret = _finalNameTextBox.SelectionStart;
                _finalNameTextBox.Text = normalized;
                _finalNameTextBox.SelectionStart = Math.Min(caret, _finalNameTextBox.Text.Length);
            }
        }
        finally
        {
            _suppressFinalNameUpdate = false;
        }

        UpdateFinalNamePreview();
    }

    private void UpdateFinalNamePreview()
    {
        var normalized = FileNameBaseNameNormalizer.NormalizeEditableBaseName(
            _finalNameTextBox.Text,
            _baseSuggestedName,
            _receivedAt,
            _pathSafetyService);
        var subprojectName = (_subprojectCombo.SelectedItem as SubprojectOption)?.Name;
        normalized = FileNameBaseNameNormalizer.PrefixSubproject(subprojectName, normalized, _pathSafetyService);
        var extension = _saveAsMsgCheck.Checked ? ".msg" : ".txt";
        var preview = $"{_receivedAt:yyyyMMdd}_{normalized}{extension}";
        _finalNamePreviewLabel.Text = "Final file name preview: " + preview;
    }

    private void PopulateRemoveList(IEnumerable<SavedProjectDefinition> savedProjects)
    {
        _removeListBox.Items.Clear();
        foreach (var proj in savedProjects
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            _removeListBox.Items.Add(new ProjectOption(proj.Name, proj.ProjectPath));
        }
    }

    private async Task RemoveProjectAsync()
    {
        _removeStatusLabel.Text = string.Empty;
        _removeStatusLabel.ForeColor = System.Drawing.Color.DarkGreen;

        if (_removeListBox.SelectedItem is not ProjectOption option)
        {
            _removeStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _removeStatusLabel.Text = "Select a project from the list first.";
            return;
        }

        try
        {
            await _settingsService.RemoveProjectAsync(option.Path);
            _projects.RemoveAll(p => string.Equals(p.Path, option.Path, StringComparison.OrdinalIgnoreCase));
            _removeListBox.Items.Remove(option);
            PopulateProjects(null);

            var settings = await _settingsService.LoadAsync();
            PopulateRemoveList(settings.SavedProjects);
            PopulateManageSubprojectProjects();

            _removeStatusLabel.Text = $"\u2713 '{option.Name}' removed from the list.";
        }
        catch (Exception exception)
        {
            _removeStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _removeStatusLabel.Text = "Could not remove: " + exception.Message;
        }
    }

    private async Task AddSubprojectAsync()
    {
        _subprojectStatusLabel.Text = string.Empty;
        _subprojectStatusLabel.ForeColor = System.Drawing.Color.DarkGreen;
        if (_manageSubprojectMainCombo.SelectedItem is not ProjectOption mainProject)
        {
            _subprojectStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _subprojectStatusLabel.Text = "Select a main project first.";
            return;
        }

        if (string.IsNullOrWhiteSpace(_subprojectNameTextBox.Text))
        {
            _subprojectStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _subprojectStatusLabel.Text = "Enter a subproject name.";
            return;
        }

        try
        {
            var subprojectName = _subprojectNameTextBox.Text.Trim();
            var saved = await _settingsService.AddSubprojectAsync(mainProject.Path, subprojectName);
            UpdateProjectOption(saved);
            PopulateProjects(mainProject.Path);
            PopulateSubprojectChoices(subprojectName);
            PopulateManageSubprojectProjects(mainProject.Path);
            _subprojectStatusLabel.Text = $"'{subprojectName}' is available under {saved.Name}; no folder was created.";
            _subprojectNameTextBox.Clear();
        }
        catch (Exception exception)
        {
            _subprojectStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _subprojectStatusLabel.Text = "Could not add subproject: " + exception.Message;
        }
    }

    private async Task RemoveSubprojectAsync()
    {
        _subprojectStatusLabel.Text = string.Empty;
        _subprojectStatusLabel.ForeColor = System.Drawing.Color.DarkGreen;
        if (_manageSubprojectMainCombo.SelectedItem is not ProjectOption mainProject
            || _manageSubprojectCombo.SelectedItem is not SubprojectOption subproject)
        {
            _subprojectStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _subprojectStatusLabel.Text = "Select a subproject to remove.";
            return;
        }

        try
        {
            await _settingsService.RemoveSubprojectAsync(mainProject.Path, subproject.Name);
            var settings = await _settingsService.LoadAsync();
            var saved = settings.SavedProjects.First(project =>
                string.Equals(project.ProjectPath, mainProject.Path, StringComparison.OrdinalIgnoreCase));
            UpdateProjectOption(saved);
            PopulateProjects(mainProject.Path);
            PopulateSubprojectChoices();
            PopulateManageSubprojectProjects(mainProject.Path);
            _subprojectStatusLabel.Text = $"'{subproject.Name}' was removed from {saved.Name}; saved files were not changed.";
        }
        catch (Exception exception)
        {
            _subprojectStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _subprojectStatusLabel.Text = "Could not remove subproject: " + exception.Message;
        }
    }

    private void UpdateProjectOption(SavedProjectDefinition saved)
    {
        _projects.RemoveAll(project => string.Equals(project.Path, saved.ProjectPath, StringComparison.OrdinalIgnoreCase));
        _projects.Add(new ProjectOption(saved.Name, saved.ProjectPath, saved.Subprojects ?? new List<string>()));
        _projects.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
    }

    private async Task AddProjectAsync()
    {
        _addStatusLabel.Text = string.Empty;
        _addStatusLabel.ForeColor = System.Drawing.Color.DarkGreen;

        if (string.IsNullOrWhiteSpace(_parentFolderTextBox.Text))
        {
            _addStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _addStatusLabel.Text = "Paste the project folder path.";
            return;
        }

        if (!Directory.Exists(_parentFolderTextBox.Text))
        {
            _addStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _addStatusLabel.Text = "That folder does not exist. Correct the path and try again.";
            return;
        }

        try
        {
            var saved = _editingProjectPath is null
                ? await _settingsService.AddProjectAsync(_projectNameTextBox.Text, _parentFolderTextBox.Text)
                : await _settingsService.EditProjectAsync(_editingProjectPath, _projectNameTextBox.Text, _parentFolderTextBox.Text);
            if (_editingProjectPath is not null)
            {
                _projects.RemoveAll(project => string.Equals(project.Path, _editingProjectPath, StringComparison.OrdinalIgnoreCase));
            }
            _projects.RemoveAll(project => string.Equals(project.Path, saved.ProjectPath, StringComparison.OrdinalIgnoreCase));
            _projects.Add(new ProjectOption(saved.Name, saved.ProjectPath, saved.Subprojects ?? new List<string>()));
            _projects.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
            PopulateProjects(saved.ProjectPath);
            var updatedSettings = await _settingsService.LoadAsync();
            PopulateRemoveList(updatedSettings.SavedProjects);
            PopulateManageSubprojectProjects(saved.ProjectPath);
            _addStatusLabel.Text = _editingProjectPath is null
                ? $"\u2713 '{saved.Name}' added and selected."
                : $"\u2713 '{saved.Name}' updated and selected.";
            _editingProjectPath = null;
            _addButton.Text = "Add Project";
            _parentFolderTextBox.Clear();
            _projectNameTextBox.Clear();
            _tabs.SelectedIndex = 0;
        }
        catch (Exception exception)
        {
            _addStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _addStatusLabel.Text = "Could not add project: " + exception.Message;
        }
    }

    private void BeginEditProject()
    {
        _removeStatusLabel.Text = string.Empty;
        if (_removeListBox.SelectedItem is not ProjectOption option)
        {
            _removeStatusLabel.ForeColor = System.Drawing.Color.DarkRed;
            _removeStatusLabel.Text = "Select a project to edit.";
            return;
        }

        _editingProjectPath = option.Path;
        _parentFolderTextBox.Text = option.Path;
        _projectNameTextBox.Text = option.Name;
        _addButton.Text = "Save Changes";
        _tabs.SelectedIndex = 1;
        _projectNameTextBox.Focus();
        _projectNameTextBox.SelectAll();
    }

    private void UpdateAddButtonState()
    {
        _addButton.Enabled = !string.IsNullOrWhiteSpace(_parentFolderTextBox.Text)
            && Directory.Exists(_parentFolderTextBox.Text.Trim());
    }

    private void UpdateLocationAndNicknameState()
    {
        var path = _parentFolderTextBox.Text.Trim();
        var isValid = Directory.Exists(path);
        _projectNameTextBox.Enabled = isValid;
        if (isValid)
        {
            _projectNameTextBox.Text = SuggestNickname(path);
        }
        else
        {
            _projectNameTextBox.Clear();
        }

        UpdateAddButtonState();
    }

    private static string SuggestNickname(string path)
    {
        var directory = new DirectoryInfo(Path.GetFullPath(path));
        if ((directory.Name.Equals("EMAIL", StringComparison.OrdinalIgnoreCase)
                || directory.Name.Equals("EMAILS", StringComparison.OrdinalIgnoreCase))
            && directory.Parent is not null)
        {
            return directory.Parent.Name;
        }

        return directory.Name;
    }

    private sealed record ProjectOption(string Name, string Path, IReadOnlyList<string>? Subprojects = null)
    {
        public override string ToString() => Directory.Exists(Path) ? Name : $"{Name} (folder unavailable)";
    }

    private sealed record SubprojectOption(string Name)
    {
        public override string ToString() => string.IsNullOrWhiteSpace(Name) ? "(No subproject)" : Name;
    }
}
