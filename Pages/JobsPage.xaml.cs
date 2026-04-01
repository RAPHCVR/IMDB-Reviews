using ImdbAiDesktop.Core.Localization;
using Microsoft.UI.Xaml.Automation;

namespace ImdbAiDesktop.Pages;

public sealed partial class JobsPage : Page
{
    public JobsPage()
    {
        ViewModel = App.GetService<JobsViewModel>();
        InitializeComponent();
        ApplyLocalizedText();
        DataContext = ViewModel;
        Loaded += JobsPage_Loaded;
        SizeChanged += JobsPage_SizeChanged;
    }

    public JobsViewModel ViewModel { get; }

    private async void JobsPage_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadSummaryAsync();
        UpdateResponsiveLayout();
    }

    private void JobsPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await LoadSummaryAsync();
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RetrySelectedAsync();
        await LoadSummaryAsync();
    }

    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.CancelSelectedAsync();
        await LoadSummaryAsync();
    }

    private async Task LoadSummaryAsync()
    {
        await ViewModel.LoadAsync();
        UpdateStatusBar();
    }

    public async Task RunAutomationScenarioAsync()
    {
        await LoadSummaryAsync();
        if (ViewModel.Jobs.Count == 0)
        {
            throw new InvalidOperationException("Jobs automation expected at least one recorded job.");
        }
    }

    private void UpdateStatusBar()
    {
        var hasError = !string.IsNullOrWhiteSpace(ViewModel.ErrorMessage);
        StatusBar.IsOpen = hasError;
        StatusBar.Severity = InfoBarSeverity.Error;
        StatusBar.Message = hasError ? ViewModel.ErrorMessage : string.Empty;
    }

    private void UpdateResponsiveLayout()
    {
        var pageWidth = ActualWidth > 0 ? ActualWidth : JobsWorkspaceGrid.ActualWidth;
        var summaryWidth = JobsSummaryPane.ActualWidth > 0 ? JobsSummaryPane.ActualWidth : pageWidth;

        HeaderDescriptionText.Visibility = pageWidth < 980 ? Visibility.Collapsed : Visibility.Visible;
        HeaderTitleText.FontSize = pageWidth < 860 ? 20 : pageWidth < 1120 ? 26 : 32;

        if (summaryWidth < 280)
        {
            SetGridPosition(RunningCard, 0, 0, 4);
            SetGridPosition(SucceededCard, 1, 0, 4);
            SetGridPosition(FailedCard, 2, 0, 4);
            SetGridPosition(CancelledCard, 3, 0, 4);
            SetMetricVisuals(true);
        }
        else if (summaryWidth < 420)
        {
            SetGridPosition(RunningCard, 0, 0, 2);
            SetGridPosition(SucceededCard, 0, 2, 2);
            SetGridPosition(FailedCard, 1, 0, 2);
            SetGridPosition(CancelledCard, 1, 2, 2);
            SetMetricVisuals(true);
        }
        else
        {
            SetGridPosition(RunningCard, 0, 0, 1);
            SetGridPosition(SucceededCard, 0, 1, 1);
            SetGridPosition(FailedCard, 0, 2, 1);
            SetGridPosition(CancelledCard, 0, 3, 1);
            SetMetricVisuals(false);
        }

        var wideLayout = pageWidth >= 780;
        if (wideLayout)
        {
            JobsPrimaryColumnDefinition.Width = new GridLength(pageWidth >= 1040 ? 320 : 280, GridUnitType.Pixel);
            JobsSecondaryColumnDefinition.Width = new GridLength(1, GridUnitType.Star);
            JobsTopRowDefinition.Height = new GridLength(1, GridUnitType.Star);
            JobsBottomRowDefinition.Height = new GridLength(0);

            SetGridPosition(JobsListPane, 0, 0);
            Grid.SetRowSpan(JobsListPane, 2);
            SetGridPosition(JobsDetailsPane, 0, 1);
            Grid.SetRowSpan(JobsDetailsPane, 2);
            return;
        }

        JobsPrimaryColumnDefinition.Width = new GridLength(1, GridUnitType.Star);
        JobsSecondaryColumnDefinition.Width = new GridLength(0);
        JobsTopRowDefinition.Height = new GridLength(pageWidth < 760 ? 0.95 : 1, GridUnitType.Star);
        JobsBottomRowDefinition.Height = new GridLength(pageWidth < 760 ? 1.05 : 1, GridUnitType.Star);

        SetGridPosition(JobsListPane, 0, 0);
        Grid.SetRowSpan(JobsListPane, 1);
        SetGridPosition(JobsDetailsPane, 1, 0);
        Grid.SetRowSpan(JobsDetailsPane, 1);
    }

    private static void SetGridPosition(FrameworkElement element, int row, int column, int columnSpan = 1)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, columnSpan);
    }

    private void SetMetricVisuals(bool compact)
    {
        var minHeight = compact ? 52d : 60d;
        var padding = compact ? new Thickness(8) : new Thickness(10);
        RunningCard.MinHeight = minHeight;
        SucceededCard.MinHeight = minHeight;
        FailedCard.MinHeight = minHeight;
        CancelledCard.MinHeight = minHeight;
        RunningCard.Padding = padding;
        SucceededCard.Padding = padding;
        FailedCard.Padding = padding;
        CancelledCard.Padding = padding;
        JobsSummaryPane.Padding = compact ? new Thickness(10) : new Thickness(12);
    }

    private void ApplyLocalizedText()
    {
        HeaderTitleText.Text = AppText.Get("Jobs.HeroTitle");
        HeaderDescriptionText.Text = AppText.Get("Jobs.HeroDescription");
        RefreshButton.Label = AppText.Get("Jobs.RefreshButton");
        RetryButton.Label = AppText.Get("Jobs.RetryButton");
        CancelButton.Label = AppText.Get("Jobs.CancelButton");
        RunningCaptionText.Text = AppText.Get("Jobs.RunningCaption");
        SucceededCaptionText.Text = AppText.Get("Jobs.SucceededCaption");
        FailedCaptionText.Text = AppText.Get("Jobs.FailedCaption");
        CancelledCaptionText.Text = AppText.Get("Jobs.CancelledCaption");
        RecordedJobsTitleText.Text = AppText.Get("Jobs.RecordedJobsTitle");
        JobArgumentsBox.Header = AppText.Get("Jobs.ArgumentsHeader");
        JobErrorBox.Header = AppText.Get("Jobs.ErrorHeader");
        JobLogBox.Header = AppText.Get("Jobs.LogHeader");

        AutomationProperties.SetName(RefreshButton, RefreshButton.Label);
        AutomationProperties.SetName(RetryButton, RetryButton.Label);
        AutomationProperties.SetName(CancelButton, CancelButton.Label);
        AutomationProperties.SetName(JobsListView, RecordedJobsTitleText.Text);
        AutomationProperties.SetName(JobArgumentsBox, JobArgumentsBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(JobErrorBox, JobErrorBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(JobLogBox, JobLogBox.Header?.ToString() ?? string.Empty);
    }
}
