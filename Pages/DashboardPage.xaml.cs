using ImdbAiDesktop.Core.Localization;
using Microsoft.UI.Xaml.Automation;

namespace ImdbAiDesktop.Pages;

public sealed partial class DashboardPage : Page
{
    public DashboardPage()
    {
        ViewModel = App.GetService<DashboardViewModel>();
        InitializeComponent();
        ApplyLocalizedText();
        DataContext = ViewModel;
        Loaded += DashboardPage_Loaded;
        SizeChanged += DashboardPage_SizeChanged;
    }

    public DashboardViewModel ViewModel { get; }

    private async void DashboardPage_Loaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
        UpdateStatusBar();
        UpdateResponsiveLayout();
    }

    public async Task RunAutomationScenarioAsync()
    {
        await ViewModel.LoadAsync();
        UpdateStatusBar();
        if (ViewModel.Summary is null)
        {
            throw new InvalidOperationException("Dashboard summary did not load during automation.");
        }
    }

    private async void SyncTopChart_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.SyncTopChartAsync();
        UpdateStatusBar();
    }

    private async void SyncPopular_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.SyncPopularMoviesAsync();
        UpdateStatusBar();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
        UpdateStatusBar();
    }

    private async void SyncList_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.SyncListAsync();
        UpdateStatusBar();
    }

    private void DashboardPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout();
    }

    private void UpdateStatusBar()
    {
        var hasError = !string.IsNullOrWhiteSpace(ViewModel.ErrorMessage);
        StatusBar.IsOpen = hasError || !string.IsNullOrWhiteSpace(ViewModel.StatusMessage);
        StatusBar.Severity = hasError ? InfoBarSeverity.Error : InfoBarSeverity.Informational;
        StatusBar.Message = hasError ? ViewModel.ErrorMessage : ViewModel.StatusMessage;
    }

    private void UpdateResponsiveLayout()
    {
        var stackQuickList = ActualWidth < 860;
        Grid.SetRow(SyncListButton, stackQuickList ? 1 : 0);
        Grid.SetColumn(SyncListButton, stackQuickList ? 0 : 1);
        Grid.SetColumnSpan(SyncListButton, stackQuickList ? 2 : 1);
        SyncListButton.HorizontalAlignment = stackQuickList ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;

        var singleColumnMetrics = ActualWidth < 760;
        SetMetricPosition(TitlesCard, singleColumnMetrics ? 0 : 0, 0, singleColumnMetrics ? 2 : 1);
        SetMetricPosition(ReviewsCard, singleColumnMetrics ? 1 : 0, singleColumnMetrics ? 0 : 1, singleColumnMetrics ? 2 : 1);
        SetMetricPosition(ChartsCard, singleColumnMetrics ? 2 : 1, 0, singleColumnMetrics ? 2 : 1);
        SetMetricPosition(ListsCard, singleColumnMetrics ? 3 : 1, singleColumnMetrics ? 0 : 1, singleColumnMetrics ? 2 : 1);
    }

    private static void SetMetricPosition(FrameworkElement element, int row, int column, int columnSpan)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, columnSpan);
    }

    private void ApplyLocalizedText()
    {
        HeroTitleText.Text = AppText.Get("Dashboard.HeroTitle");
        HeroDescriptionText.Text = AppText.Get("Dashboard.HeroDescription");
        SyncTopChartButton.Label = AppText.Get("Dashboard.SyncTopButton");
        SyncPopularButton.Label = AppText.Get("Dashboard.SyncPopularButton");
        RefreshButton.Label = AppText.Get("Dashboard.RefreshButton");
        QuickListTitleText.Text = AppText.Get("Dashboard.QuickListTitle");
        QuickListDescriptionText.Text = AppText.Get("Dashboard.QuickListDescription");
        ListIdTextBox.PlaceholderText = AppText.Get("Dashboard.ListIdPlaceholder");
        SyncListButton.Content = AppText.Get("Dashboard.SyncListButton");
        TitlesCaptionText.Text = AppText.Get("Dashboard.TitlesCaption");
        TitlesDescriptionText.Text = AppText.Get("Dashboard.TitlesDescription");
        ReviewsCaptionText.Text = AppText.Get("Dashboard.ReviewsCaption");
        ReviewsDescriptionText.Text = AppText.Get("Dashboard.ReviewsDescription");
        ChartsCaptionText.Text = AppText.Get("Dashboard.ChartsCaption");
        ChartsDescriptionText.Text = AppText.Get("Dashboard.ChartsDescription");
        ListsCaptionText.Text = AppText.Get("Dashboard.ListsCaption");
        ListsDescriptionText.Text = AppText.Get("Dashboard.ListsDescription");
        RecentJobsTitleText.Text = AppText.Get("Dashboard.RecentJobsTitle");

        AutomationProperties.SetName(SyncTopChartButton, SyncTopChartButton.Label);
        AutomationProperties.SetName(SyncPopularButton, SyncPopularButton.Label);
        AutomationProperties.SetName(RefreshButton, RefreshButton.Label);
        AutomationProperties.SetName(ListIdTextBox, ListIdTextBox.PlaceholderText);
        AutomationProperties.SetName(SyncListButton, SyncListButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(RecentJobsRepeater, RecentJobsTitleText.Text);
    }
}
