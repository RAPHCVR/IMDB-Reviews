using ImdbAiDesktop.Core.Localization;
using Microsoft.UI.Xaml.Automation;

namespace ImdbAiDesktop.Pages;

public sealed partial class SettingsPage : Page
{
    private const string AutomationStartParameterEnvironmentVariable = "IMDB_AI_DESKTOP_START_PARAMETER";
    private bool suppressUiLanguageSelection;

    public SettingsPage()
    {
        ViewModel = App.GetService<SettingsViewModel>();
        InitializeComponent();
        ApplyLocalizedText();
        DataContext = ViewModel;
        Loaded += SettingsPage_Loaded;
        SizeChanged += SettingsPage_SizeChanged;
    }

    public SettingsViewModel ViewModel { get; }

    private async void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        await ReloadAsync();
        UpdateResponsiveLayout();
    }

    private async void Doctor_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RunDoctorAsync();
        UpdateStatusBar();
    }

    private async void Reload_Click(object sender, RoutedEventArgs e)
    {
        await ReloadAsync();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.SaveAsync();
        UpdateStatusBar();
    }

    private async void RefreshStorage_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RefreshStorageSnapshotAsync();
        UpdateStatusBar();
    }

    private async void CompactDatabase_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.CompactDatabaseAsync();
        UpdateStatusBar();
    }

    private void ApplyDefaults_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ApplyRecommendedDefaults();
        SyncUiLanguageSelection();
        UpdateStatusBar();
        UpdateResponsiveLayout();
    }

    private void IntegrationsHelpButton_Click(object sender, RoutedEventArgs e)
    {
        IntegrationsHelpTip.IsOpen = true;
    }

    private void IntegrationsHelpTip_ActionButtonClick(TeachingTip sender, object args)
    {
        sender.IsOpen = false;
    }

    private void OpenAiApiKeyBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        ViewModel.OpenAiApiKey = OpenAiApiKeyBox.Password;
    }

    private async Task ReloadAsync()
    {
        await ViewModel.LoadAsync();
        SyncUiLanguageSelection();
        OpenAiApiKeyBox.Password = ViewModel.OpenAiApiKey ?? string.Empty;
        UpdateStatusBar();
        UpdateResponsiveLayout();
    }

    private void UiLanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressUiLanguageSelection)
        {
            return;
        }

        if (UiLanguageBox.SelectedItem is AppUiLanguageOption option)
        {
            ViewModel.UiLanguage = option.Value;
        }
    }

    public async Task RunAutomationScenarioAsync()
    {
        await ReloadAsync();
        await ViewModel.RunDoctorAsync();
        UpdateStatusBar();
        if (!string.IsNullOrWhiteSpace(ViewModel.ErrorMessage))
        {
            throw new InvalidOperationException($"Settings automation failed: {ViewModel.ErrorMessage}");
        }

        SelectRequestedAutomationTab();
    }

    private void UpdateStatusBar()
    {
        var hasError = !string.IsNullOrWhiteSpace(ViewModel.ErrorMessage);
        StatusBar.IsOpen = hasError || !string.IsNullOrWhiteSpace(ViewModel.StatusMessage);
        StatusBar.Severity = hasError ? InfoBarSeverity.Error : InfoBarSeverity.Informational;
        StatusBar.Message = hasError ? ViewModel.ErrorMessage : ViewModel.StatusMessage;
    }

    private void SettingsPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout();
    }

    private void UpdateResponsiveLayout()
    {
        if (ActualWidth < 860)
        {
            SetRequestDefaultsColumns(new GridLength(1, GridUnitType.Star), new GridLength(0), new GridLength(0));
            SetRequestDefaultsPosition(UiLanguageBox, row: 0, column: 0);
            SetRequestDefaultsPosition(LocaleBox, row: 1, column: 0);
            SetRequestDefaultsPosition(CountryBox, row: 2, column: 0);
            SetRequestDefaultsPosition(TimeoutBox, row: 3, column: 0);
            SetRequestDefaultsPosition(DelayBox, row: 4, column: 0);
            SetRequestDefaultsPosition(ConcurrencyBox, row: 5, column: 0);
            ApplySummaryLayout(singleColumn: true);
            return;
        }

        if (ActualWidth < 1180)
        {
            SetRequestDefaultsColumns(new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(0));
            SetRequestDefaultsPosition(UiLanguageBox, row: 0, column: 0, columnSpan: 2);
            SetRequestDefaultsPosition(LocaleBox, row: 1, column: 0);
            SetRequestDefaultsPosition(CountryBox, row: 1, column: 1);
            SetRequestDefaultsPosition(TimeoutBox, row: 2, column: 0);
            SetRequestDefaultsPosition(DelayBox, row: 2, column: 1);
            SetRequestDefaultsPosition(ConcurrencyBox, row: 3, column: 0, columnSpan: 2);
            ApplySummaryLayout(singleColumn: true);
            return;
        }

        SetRequestDefaultsColumns(new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star));
        SetRequestDefaultsPosition(UiLanguageBox, row: 0, column: 0);
        SetRequestDefaultsPosition(LocaleBox, row: 0, column: 1);
        SetRequestDefaultsPosition(CountryBox, row: 0, column: 2);
        SetRequestDefaultsPosition(TimeoutBox, row: 1, column: 0);
        SetRequestDefaultsPosition(DelayBox, row: 1, column: 1);
        SetRequestDefaultsPosition(ConcurrencyBox, row: 1, column: 2);
        ApplySummaryLayout(singleColumn: false);
    }

    private static void SetRequestDefaultsPosition(FrameworkElement element, int row, int column, int columnSpan = 1)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, columnSpan);
    }

    private void SetRequestDefaultsColumns(GridLength first, GridLength second, GridLength third)
    {
        RequestDefaultsGrid.ColumnDefinitions[0].Width = first;
        RequestDefaultsGrid.ColumnDefinitions[1].Width = second;
        RequestDefaultsGrid.ColumnDefinitions[2].Width = third;
    }

    private void ApplySummaryLayout(bool singleColumn)
    {
        SummaryGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        SummaryGrid.ColumnDefinitions[1].Width = singleColumn ? new GridLength(0) : new GridLength(1, GridUnitType.Star);

        if (singleColumn)
        {
            SetSummaryPosition(SummaryWorkerCard, 0, 0);
            SetSummaryPosition(SummaryIntegrationsCard, 1, 0);
            SetSummaryPosition(SummaryTextCard, 2, 0);
            Grid.SetColumnSpan(SummaryTextCard, 1);
            return;
        }

        SetSummaryPosition(SummaryWorkerCard, 0, 0);
        SetSummaryPosition(SummaryIntegrationsCard, 0, 1);
        SetSummaryPosition(SummaryTextCard, 1, 0);
        Grid.SetColumnSpan(SummaryTextCard, 2);
    }

    private static void SetSummaryPosition(FrameworkElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
    }

    private void SyncUiLanguageSelection()
    {
        var selectedIndex = 0;
        var options = ViewModel.UiLanguageOptions;
        for (var index = 0; index < options.Count; index++)
        {
            if (options[index].Value != ViewModel.UiLanguage)
            {
                continue;
            }

            selectedIndex = index;
            break;
        }

        suppressUiLanguageSelection = true;
        UiLanguageBox.SelectedIndex = selectedIndex;
        suppressUiLanguageSelection = false;
    }

    private void SelectRequestedAutomationTab()
    {
        var requestedTab = Environment.GetEnvironmentVariable(AutomationStartParameterEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(requestedTab))
        {
            return;
        }

        SettingsTabView.SelectedIndex = requestedTab.Trim().ToLowerInvariant() switch
        {
            "general" => 0,
            "integrations" => 1,
            "advanced" => 2,
            "summary" => 3,
            _ => SettingsTabView.SelectedIndex
        };

        UpdateResponsiveLayout();
        UpdateLayout();
    }

    private void ApplyLocalizedText()
    {
        PageTitleText.Text = AppText.Get("Settings.PageTitle");
        PageDescriptionText.Text = AppText.Get("Settings.PageDescription");

        SaveButton.Label = AppText.Get("Settings.SaveButton");
        DoctorButton.Label = AppText.Get("Settings.DoctorButton");
        ReloadButton.Label = AppText.Get("Settings.ReloadButton");
        ApplyDefaultsButton.Label = AppText.Get("Settings.ApplyDefaultsButton");

        GeneralTab.Header = AppText.Get("Settings.GeneralTab");
        IntegrationsTab.Header = AppText.Get("Settings.IntegrationsTab");
        AdvancedTab.Header = AppText.Get("Settings.AdvancedTab");
        SummaryTab.Header = AppText.Get("Settings.SummaryTab");

        RequestDefaultsTitleText.Text = AppText.Get("Settings.RequestDefaultsTitle");
        RequestDefaultsDescriptionText.Text = AppText.Get("Settings.RequestDefaultsDescription");
        UiLanguageBox.Header = AppText.Get("Settings.UiLanguageHeader");
        LocaleBox.Header = AppText.Get("Settings.LocaleHeader");
        CountryBox.Header = AppText.Get("Settings.CountryHeader");
        TimeoutBox.Header = AppText.Get("Settings.TimeoutHeader");
        DelayBox.Header = AppText.Get("Settings.DelayHeader");
        ConcurrencyBox.Header = AppText.Get("Settings.ConcurrencyHeader");

        StorageTitleText.Text = AppText.Get("Settings.StorageTitle");
        DatabasePathBox.Header = AppText.Get("Settings.DatabasePathHeader");
        StorageDescriptionText.Text = AppText.Get("Settings.StorageDescription");
        StorageSnapshotCaptionText.Text = AppText.Get("Settings.StorageSnapshotCaption");
        RefreshStorageButton.Content = AppText.Get("Settings.StorageRefreshButton");
        CompactDatabaseButton.Content = AppText.Get("Settings.StorageCompactButton");
        StorageMaintenanceHintText.Text = AppText.Get("Settings.StorageMaintenanceHint");

        IntegrationsTitleText.Text = AppText.Get("Settings.IntegrationsTitle");
        IntegrationsDescriptionText.Text = AppText.Get("Settings.IntegrationsDescription");
        IntegrationsHelpButton.Content = AppText.Get("Settings.IntegrationsHelpButton");
        IntegrationsHelpTip.Title = AppText.Get("Settings.IntegrationsHelpTitle");
        IntegrationsHelpTip.Subtitle = AppText.Get("Settings.IntegrationsHelpSubtitle");
        IntegrationsHelpTip.ActionButtonContent = AppText.Get("Settings.IntegrationsHelpAction");
        IntegrationsHelpTip.CloseButtonContent = AppText.Get("Settings.CloseButton");
        IntegrationsStatusInfoBar.Title = AppText.Get("Settings.IntegrationsStatusTitle");

        OpenAiTitleText.Text = AppText.Get("Settings.OpenAiTitle");
        OpenAiModelCaptionText.Text = AppText.Get("Settings.OpenAiModelCaption");
        OpenAiModelDescriptionText.Text = AppText.Get("Settings.OpenAiModelDescription");
        AskProfilesCaptionText.Text = AppText.Get("Settings.AskProfilesCaption");
        AskProfileFastText.Text = AppText.Get("Settings.AskProfileFast");
        AskProfileBalancedText.Text = AppText.Get("Settings.AskProfileBalanced");
        AskProfileDeepText.Text = AppText.Get("Settings.AskProfileDeep");
        OpenAiApiKeyBox.Header = AppText.Get("Settings.OpenAiApiKeyHeader");
        OpenAiSecretHelpText.Text = AppText.Get("Settings.OpenAiSecretDescription");

        AdvancedInfoBar.Title = AppText.Get("Settings.AdvancedInfoTitle");
        AdvancedInfoBar.Message = AppText.Get("Settings.AdvancedInfoMessage");
        WorkerProcessExpander.Header = AppText.Get("Settings.WorkerProcessHeader");
        WorkerCommandBox.Header = AppText.Get("Settings.WorkerCommandHeader");
        WorkerDirectoryBox.Header = AppText.Get("Settings.WorkerDirectoryHeader");
        WorkerDirectoryHelpText.Text = AppText.Get("Settings.WorkerDirectoryDescription");
        SnapshotExpander.Header = AppText.Get("Settings.SnapshotHeader");
        SnapshotRequestPacingText.Text = AppText.Get("Settings.SnapshotRequestPacing");
        SnapshotStorageText.Text = AppText.Get("Settings.SnapshotStorage");
        SnapshotStorageHelpText.Text = AppText.Get("Settings.SnapshotStorageDescription");

        SummaryWorkerCaptionText.Text = AppText.Get("Settings.SummaryWorkerCaption");
        SummaryIntegrationsCaptionText.Text = AppText.Get("Settings.SummaryIntegrationsCaption");
        SummaryTitleText.Text = AppText.Get("Settings.SummaryTitle");
        SummaryStorageCaptionText.Text = AppText.Get("Settings.SummaryStorageCaption");
        SummaryRequestDefaultsCaptionText.Text = AppText.Get("Settings.SummaryRequestDefaultsCaption");
        SummaryGroundedAiCaptionText.Text = AppText.Get("Settings.SummaryGroundedAiCaption");

        AutomationProperties.SetName(SaveButton, SaveButton.Label);
        AutomationProperties.SetName(DoctorButton, DoctorButton.Label);
        AutomationProperties.SetName(ReloadButton, ReloadButton.Label);
        AutomationProperties.SetName(ApplyDefaultsButton, ApplyDefaultsButton.Label);
        AutomationProperties.SetName(UiLanguageBox, UiLanguageBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(LocaleBox, LocaleBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(CountryBox, CountryBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(TimeoutBox, TimeoutBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(DelayBox, DelayBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(ConcurrencyBox, ConcurrencyBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(DatabasePathBox, DatabasePathBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(RefreshStorageButton, RefreshStorageButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(CompactDatabaseButton, CompactDatabaseButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(OpenAiApiKeyBox, OpenAiApiKeyBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(WorkerCommandBox, WorkerCommandBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(WorkerDirectoryBox, WorkerDirectoryBox.Header?.ToString() ?? string.Empty);
    }
}
