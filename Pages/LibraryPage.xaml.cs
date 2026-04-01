using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml;
using ImdbAiDesktop.Core.Localization;
using Microsoft.UI.Xaml.Automation;

namespace ImdbAiDesktop.Pages;

public sealed partial class LibraryPage : Page
{
    private const string AutomationStartParameterEnvironmentVariable = "IMDB_AI_DESKTOP_START_PARAMETER";
    private const double SectionCardPadding = 22d;
    private const double CompactSearchPlaceholderWidth = 620d;
    private bool suppressSearchModeChange;
    private bool advancedFiltersExpanded;

    public LibraryPage()
    {
        ViewModel = App.GetService<LibraryViewModel>();
        InitializeComponent();
        ApplyLocalizedText();
        DataContext = ViewModel;
        Loaded += LibraryPage_Loaded;
        SizeChanged += LibraryPage_SizeChanged;
        WorkspaceGrid.SizeChanged += WorkspaceGrid_SizeChanged;
    }

    public LibraryViewModel ViewModel { get; }

    private async void LibraryPage_Loaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoadAsync();
        ApplyRequestedAutomationStartState();
        SyncSearchModeSelection();
        SyncLibraryFilterSelections();
        UpdateVisualState();
        UpdateStatusBar();
        UpdateResponsiveLayout();
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, UpdateResponsiveLayout);
        if (advancedFiltersExpanded)
        {
            _ = EnsureSearchPaneStartsAtTopAsync();
        }
    }

    private async void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        await RunSearchAsync();
    }

    private async void RunSearch_Click(object sender, RoutedEventArgs e)
    {
        await RunSearchAsync();
    }

    private async void SearchModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressSearchModeChange)
        {
            return;
        }

        ViewModel.SelectedSearchMode = SearchModeBox.SelectedIndex == 1 ? SearchMode.Library : SearchMode.Discover;
        if (IsLoaded)
        {
            await RunSearchAsync();
        }
    }

    private async void AdvancedFiltersToggleButton_Checked(object sender, RoutedEventArgs e)
    {
        advancedFiltersExpanded = true;
        UpdateVisualState();
        UpdateResponsiveLayout();
        await EnsureSearchPaneStartsAtTopAsync();
    }

    private void AdvancedFiltersToggleButton_Unchecked(object sender, RoutedEventArgs e)
    {
        advancedFiltersExpanded = false;
        UpdateVisualState();
        UpdateResponsiveLayout();
    }

    private void ResetFilters_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SearchText = string.Empty;
        ViewModel.Genre = string.Empty;
        ViewModel.TitleType = string.Empty;
        ViewModel.Chart = string.Empty;
        ViewModel.MinYearText = null;
        ViewModel.MaxYearText = null;
        ViewModel.MinRatingText = null;
        ViewModel.MaxRatingText = null;
        ViewModel.ReviewKeywordText = null;
        ViewModel.StatusMessage = AppText.Get("Library.FiltersReset");
        StatusBar.IsOpen = false;
        SyncLibraryFilterSelections();
        UpdateVisualState();
    }

    private async void ImportResult_Click(SplitButton sender, SplitButtonClickEventArgs args)
    {
        if (GetSearchResultItem(sender) is not SearchResultItem item || item.IsInLibrary)
        {
            return;
        }

        var importTask = ViewModel.ImportQuickAsync(item);
        UpdateVisualState();
        UpdateStatusBar();
        await importTask;
        ResultsListView.UpdateLayout();
        UpdateVisualState();
        UpdateStatusBar();
    }

    private async void ImportQuickPreset_Click(object sender, RoutedEventArgs e)
    {
        if (GetSearchResultItem(sender) is not SearchResultItem item || item.IsInLibrary)
        {
            return;
        }

        var importTask = ViewModel.ImportQuickAsync(item);
        UpdateVisualState();
        UpdateStatusBar();
        await importTask;
        ResultsListView.UpdateLayout();
        UpdateVisualState();
        UpdateStatusBar();
    }

    private async void ImportDeepPreset_Click(object sender, RoutedEventArgs e)
    {
        if (GetSearchResultItem(sender) is not SearchResultItem item || item.IsInLibrary)
        {
            return;
        }

        var importTask = ViewModel.ImportDeepAsync(item);
        UpdateVisualState();
        UpdateStatusBar();
        await importTask;
        ResultsListView.UpdateLayout();
        UpdateVisualState();
        UpdateStatusBar();
    }

    private async void ImportAllPreset_Click(object sender, RoutedEventArgs e)
    {
        if (GetSearchResultItem(sender) is not SearchResultItem item || item.IsInLibrary)
        {
            return;
        }

        var importTask = ViewModel.ImportAllAsync(item);
        UpdateVisualState();
        UpdateStatusBar();
        await importTask;
        ResultsListView.UpdateLayout();
        UpdateVisualState();
        UpdateStatusBar();
    }

    private void OpenResult_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SearchResultItem item && item.CanOpenLocalDetails)
        {
            NavigationCoordinator.Navigate("title-details", item.Id);
        }
    }

    private async void OpenImdbResult_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SearchResultItem item || string.IsNullOrWhiteSpace(item.Id))
        {
            return;
        }

        _ = await Windows.System.Launcher.LaunchUriAsync(new Uri($"https://www.imdb.com/title/{item.Id}/"));
    }

    private async void RemoveLocalData_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SearchResultItem item || !item.CanDeleteLocalData)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = AppText.Get("Library.RemoveLocalDialogTitle"),
            Content = AppText.Format("Library.RemoveLocalDialogContent", item.Name),
            PrimaryButtonText = AppText.Get("Library.RemoveLocalDialogPrimary"),
            CloseButtonText = AppText.Get("Library.RemoveLocalDialogCancel"),
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        await ViewModel.RemoveLocalDataAsync(item);
        ResultsListView.UpdateLayout();
        UpdateVisualState();
        UpdateStatusBar();
        UpdateResponsiveLayout();
    }

    private async Task RunSearchAsync()
    {
        await ViewModel.SearchAsync();
        UpdateVisualState();
        UpdateStatusBar();
        UpdateResponsiveLayout();
    }

    private void LibraryPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout();
    }

    private void WorkspaceGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout();
    }

    private void SearchPane_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (!advancedFiltersExpanded || SearchPaneScrollViewer.ScrollableHeight <= 0)
        {
            return;
        }

        var delta = e.GetCurrentPoint(SearchPaneScrollViewer).Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        var newVerticalOffset = Math.Clamp(
            SearchPaneScrollViewer.VerticalOffset - delta,
            0d,
            SearchPaneScrollViewer.ScrollableHeight);

        _ = SearchPaneScrollViewer.ChangeView(null, newVerticalOffset, null, true);
        e.Handled = true;
    }

    public async Task<string?> RunAutomationScenarioAsync(string query, string reviewKeyword)
    {
        ViewModel.SelectedSearchMode = SearchMode.Discover;
        SyncSearchModeSelection();

        ViewModel.SearchText = query;
        ViewModel.Genre = string.Empty;
        ViewModel.TitleType = string.Empty;
        ViewModel.Chart = string.Empty;
        ViewModel.MinYearText = null;
        ViewModel.MaxYearText = null;
        ViewModel.MinRatingText = null;
        ViewModel.MaxRatingText = null;
        ViewModel.ReviewKeywordText = null;
        SyncLibraryFilterSelections();

        await RunSearchAsync();
        var firstDiscoverResult = ViewModel.Results.FirstOrDefault();
        if (firstDiscoverResult is null)
        {
            throw new InvalidOperationException("Discover mode returned no results during automation.");
        }

        var requestedMode = Environment.GetEnvironmentVariable(AutomationStartParameterEnvironmentVariable);
        var captureAdvancedFilters = string.Equals(requestedMode, "discover-filters", StringComparison.OrdinalIgnoreCase);
        if (captureAdvancedFilters)
        {
            advancedFiltersExpanded = true;
            AdvancedFiltersToggleButton.IsChecked = true;
            UpdateVisualState();
            UpdateResponsiveLayout();
            await EnsureSearchPaneStartsAtTopAsync();
            return firstDiscoverResult.Id;
        }

        if (string.Equals(requestedMode, "discover", StringComparison.OrdinalIgnoreCase))
        {
            return firstDiscoverResult.Id;
        }

        if (!firstDiscoverResult.IsInLibrary)
        {
            await ViewModel.ImportAsync(firstDiscoverResult);
            UpdateVisualState();
            UpdateStatusBar();
        }

        ViewModel.SelectedSearchMode = SearchMode.Library;
        SyncSearchModeSelection();

        ViewModel.SearchText = query;
        ViewModel.ReviewKeywordText = reviewKeyword;
        await RunSearchAsync();

        var importedResult = ViewModel.Results.FirstOrDefault(item => item.Id == firstDiscoverResult.Id) ?? firstDiscoverResult;
        if (!importedResult.IsInLibrary)
        {
            throw new InvalidOperationException("Imported title did not appear in the local library during automation.");
        }

        return importedResult.Id;
    }

    private void UpdateVisualState()
    {
        var showAdvancedFilters = advancedFiltersExpanded;
        AdvancedFiltersPanel.Visibility = showAdvancedFilters ? Visibility.Visible : Visibility.Collapsed;
        ReviewKeywordBox.Visibility = ViewModel.SelectedSearchMode == SearchMode.Library ? Visibility.Visible : Visibility.Collapsed;
        AdvancedFiltersToggleButton.Content = AppText.Get(showAdvancedFilters ? "Library.HideFiltersButton" : "Library.MoreFiltersButton");
        AutomationProperties.SetName(AdvancedFiltersToggleButton, AdvancedFiltersToggleButton.Content?.ToString() ?? string.Empty);

        ResultsSummaryText.Text = ViewModel.ErrorMessage ?? ViewModel.StatusMessage ?? string.Empty;
        var hasResults = ViewModel.Results.Count > 0;
        ResultsListView.Visibility = hasResults ? Visibility.Visible : Visibility.Collapsed;
        EmptyStateBorder.Visibility = hasResults ? Visibility.Collapsed : Visibility.Visible;
        EmptyStateText.Text = ViewModel.SelectedSearchMode == SearchMode.Discover
            ? AppText.Get("Library.EmptyDiscover")
            : AppText.Get("Library.EmptyLibrary");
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
        var workspaceWidth = GetWorkspaceWidth();
        if (workspaceWidth <= 0)
        {
            return;
        }

        var splitLayout = workspaceWidth >= 980;
        var workspaceHeight = GetWorkspaceHeight();
        var searchColumnWidth = splitLayout
            ? (workspaceWidth >= 1500 ? 420d : workspaceWidth >= 1240 ? 392d : 360d)
            : workspaceWidth;
        var compressHeaderForFilters = advancedFiltersExpanded && workspaceHeight > 0 && workspaceHeight < 860;

        HeaderDescriptionText.Visibility = workspaceWidth < 920 || compressHeaderForFilters ? Visibility.Collapsed : Visibility.Visible;
        HeaderTitleText.FontSize = compressHeaderForFilters
            ? (workspaceWidth < 1160 ? 24 : 28)
            : workspaceWidth < 820 ? 20 : workspaceWidth < 1160 ? 26 : 32;

        SearchPaneColumnDefinition.Width = new GridLength(splitLayout ? searchColumnWidth : 1, splitLayout ? GridUnitType.Pixel : GridUnitType.Star);
        ResultsPaneColumnDefinition.Width = splitLayout ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        SearchPaneRowDefinition.Height = splitLayout ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        ResultsPaneRowDefinition.Height = splitLayout ? new GridLength(0) : new GridLength(1, GridUnitType.Star);

        SearchPane.VerticalAlignment = splitLayout ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        SetGridPosition(SearchPane, 0, 0, splitLayout ? 1 : 2);
        Grid.SetRowSpan(SearchPane, 1);
        SetGridPosition(ResultsPane, splitLayout ? 0 : 1, splitLayout ? 1 : 0, splitLayout ? 1 : 2);
        Grid.SetRowSpan(ResultsPane, 1);

        ApplySearchPaneHeight(splitLayout, workspaceHeight);

        var controlWidth = GetSearchPaneContentWidth(searchColumnWidth);
        ApplySearchCommandLayout(controlWidth);
        UpdateSearchBoxPlaceholder(controlWidth);

        var stackedQuickFilters = controlWidth < 900;
        SetGridPosition(GenreBox, row: 0, column: 0, columnSpan: stackedQuickFilters ? 3 : 1);
        SetGridPosition(TitleTypeBox, row: stackedQuickFilters ? 1 : 0, column: stackedQuickFilters ? 0 : 1, columnSpan: stackedQuickFilters ? 3 : 1);
        SetGridPosition(ChartBox, row: stackedQuickFilters ? 2 : 0, column: stackedQuickFilters ? 0 : 2, columnSpan: stackedQuickFilters ? 3 : 1);

        if (controlWidth < 640)
        {
            SetGridPosition(MinYearBox, row: 0, column: 0, columnSpan: 4);
            SetGridPosition(MaxYearBox, row: 1, column: 0, columnSpan: 4);
            SetGridPosition(MinRatingBox, row: 2, column: 0, columnSpan: 4);
            SetGridPosition(MaxRatingBox, row: 3, column: 0, columnSpan: 4);
            return;
        }

        if (controlWidth < 980)
        {
            SetGridPosition(MinYearBox, row: 0, column: 0, columnSpan: 2);
            SetGridPosition(MaxYearBox, row: 0, column: 2, columnSpan: 2);
            SetGridPosition(MinRatingBox, row: 1, column: 0, columnSpan: 2);
            SetGridPosition(MaxRatingBox, row: 1, column: 2, columnSpan: 2);
            return;
        }

        SetGridPosition(MinYearBox, row: 0, column: 0);
        SetGridPosition(MaxYearBox, row: 0, column: 1);
        SetGridPosition(MinRatingBox, row: 0, column: 2);
        SetGridPosition(MaxRatingBox, row: 0, column: 3);
    }

    private void ApplySearchCommandLayout(double commandWidth)
    {
        if (commandWidth >= 720)
        {
            SearchCommandColumn0.Width = new GridLength(1, GridUnitType.Star);
            SearchCommandColumn1.Width = new GridLength(164);
            SearchCommandColumn2.Width = GridLength.Auto;
            SearchCommandColumn3.Width = GridLength.Auto;
            SearchCommandColumn4.Width = GridLength.Auto;

            SearchCommandRow0.Height = GridLength.Auto;
            SearchCommandRow1.Height = new GridLength(0);
            SearchCommandRow2.Height = new GridLength(0);
            SearchCommandRow3.Height = new GridLength(0);
            SearchCommandRow4.Height = new GridLength(0);

            SetGridPosition(SearchBox, 0, 0, 1);
            SetGridPosition(SearchModeBox, 0, 1, 1);
            SetGridPosition(RunSearchButton, 0, 2, 1);
            SetGridPosition(ResetFiltersButton, 0, 3, 1);
            SetGridPosition(AdvancedFiltersToggleButton, 0, 4, 1);

            RunSearchButton.HorizontalAlignment = HorizontalAlignment.Left;
            ResetFiltersButton.HorizontalAlignment = HorizontalAlignment.Left;
            AdvancedFiltersToggleButton.HorizontalAlignment = HorizontalAlignment.Left;
            return;
        }

        if (commandWidth >= 320)
        {
            SearchCommandColumn0.Width = new GridLength(1, GridUnitType.Star);
            SearchCommandColumn1.Width = new GridLength(1, GridUnitType.Star);
            SearchCommandColumn2.Width = new GridLength(0);
            SearchCommandColumn3.Width = new GridLength(0);
            SearchCommandColumn4.Width = new GridLength(0);

            SearchCommandRow0.Height = GridLength.Auto;
            SearchCommandRow1.Height = GridLength.Auto;
            SearchCommandRow2.Height = GridLength.Auto;
            SearchCommandRow3.Height = GridLength.Auto;
            SearchCommandRow4.Height = new GridLength(0);

            SetGridPosition(SearchBox, 0, 0, 2);
            SetGridPosition(SearchModeBox, 1, 0, 2);
            SetGridPosition(RunSearchButton, 2, 0, 1);
            SetGridPosition(ResetFiltersButton, 2, 1, 1);
            SetGridPosition(AdvancedFiltersToggleButton, 3, 0, 2);

            RunSearchButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            ResetFiltersButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            AdvancedFiltersToggleButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            return;
        }

        SearchCommandColumn0.Width = new GridLength(1, GridUnitType.Star);
        SearchCommandColumn1.Width = new GridLength(0);
        SearchCommandColumn2.Width = new GridLength(0);
        SearchCommandColumn3.Width = new GridLength(0);
        SearchCommandColumn4.Width = new GridLength(0);

        SearchCommandRow0.Height = GridLength.Auto;
        SearchCommandRow1.Height = GridLength.Auto;
        SearchCommandRow2.Height = GridLength.Auto;
        SearchCommandRow3.Height = GridLength.Auto;
        SearchCommandRow4.Height = GridLength.Auto;

        SetGridPosition(SearchBox, 0, 0, 1);
        SetGridPosition(SearchModeBox, 1, 0, 1);
        SetGridPosition(RunSearchButton, 2, 0, 1);
        SetGridPosition(ResetFiltersButton, 3, 0, 1);
        SetGridPosition(AdvancedFiltersToggleButton, 4, 0, 1);

        RunSearchButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        ResetFiltersButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        AdvancedFiltersToggleButton.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    private double GetWorkspaceWidth()
    {
        if (WorkspaceGrid.ActualWidth > 0)
        {
            return WorkspaceGrid.ActualWidth;
        }

        if (ActualWidth > 0)
        {
            return Math.Max(0, ActualWidth - 48);
        }

        return 0;
    }

    private void ApplyRequestedAutomationStartState()
    {
        var requestedMode = Environment.GetEnvironmentVariable(AutomationStartParameterEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(requestedMode))
        {
            return;
        }

        var useDiscoverMode =
            string.Equals(requestedMode, "discover", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(requestedMode, "discover-filters", StringComparison.OrdinalIgnoreCase);

        if (useDiscoverMode)
        {
            ViewModel.SelectedSearchMode = SearchMode.Discover;
            SyncSearchModeSelection();
        }

        if (string.Equals(requestedMode, "discover-filters", StringComparison.OrdinalIgnoreCase))
        {
            advancedFiltersExpanded = true;
            AdvancedFiltersToggleButton.IsChecked = true;
        }
    }

    private double GetWorkspaceHeight()
    {
        if (WorkspaceGrid.ActualHeight > 0)
        {
            return WorkspaceGrid.ActualHeight;
        }

        return 0;
    }

    private void ApplySearchPaneHeight(bool splitLayout, double workspaceHeight)
    {
        if (workspaceHeight <= 0)
        {
            SearchPane.Height = double.NaN;
            SearchPane.MaxHeight = double.PositiveInfinity;
            SearchPaneScrollViewer.Height = double.NaN;
            SearchPaneScrollViewer.MaxHeight = double.PositiveInfinity;
            return;
        }

        if (splitLayout)
        {
            SearchPane.Height = workspaceHeight;
            SearchPane.MaxHeight = workspaceHeight;
            SearchPaneScrollViewer.Height = Math.Max(0, workspaceHeight - (SectionCardPadding * 2));
            SearchPaneScrollViewer.MaxHeight = double.PositiveInfinity;
            return;
        }

        SearchPane.Height = double.NaN;
        var searchPaneMaxHeight = Math.Min(
                workspaceHeight,
                Math.Max(
                    240d,
                    Math.Min(workspaceHeight - 96d, workspaceHeight * 0.58d)));

        SearchPane.MaxHeight = searchPaneMaxHeight;
        SearchPaneScrollViewer.Height = advancedFiltersExpanded
            ? Math.Max(0, searchPaneMaxHeight - (SectionCardPadding * 2))
            : double.NaN;
        SearchPaneScrollViewer.MaxHeight = searchPaneMaxHeight;
    }

    private double GetSearchPaneContentWidth(double fallbackOuterWidth)
    {
        var paneWidth = SearchPane.ActualWidth > 0 ? SearchPane.ActualWidth : fallbackOuterWidth;
        return Math.Max(0, paneWidth - 44);
    }

    private static void SetGridPosition(FrameworkElement element, int row, int column, int columnSpan = 1)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, columnSpan);
    }

    private async Task EnsureSearchPaneStartsAtTopAsync()
    {
        await Task.Yield();
        await Task.Delay(70);

        SearchPaneScrollViewer.UpdateLayout();
        SearchPaneScrollViewer.ChangeView(null, 0, null, true);
        SearchBox.Focus(FocusState.Programmatic);
        SearchBox.StartBringIntoView(new BringIntoViewOptions
        {
            AnimationDesired = false,
            VerticalAlignmentRatio = 0,
        });
        SearchPaneScrollViewer.ChangeView(null, 0, null, true);
    }

    private SearchResultItem? GetSearchResultItem(object? sender)
    {
        if (sender is FrameworkElement element && element.DataContext is SearchResultItem item)
        {
            return item;
        }

        if (sender is MenuFlyoutItem menuFlyoutItem &&
            menuFlyoutItem.Tag is string titleId &&
            !string.IsNullOrWhiteSpace(titleId))
        {
            return ViewModel.Results.FirstOrDefault(result => string.Equals(result.Id, titleId, StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private void ApplyLocalizedText()
    {
        HeaderTitleText.Text = AppText.Get("Library.HeroTitle");
        HeaderDescriptionText.Text = AppText.Get("Library.HeroDescription");
        UpdateSearchBoxPlaceholder(GetSearchPaneContentWidth(GetWorkspaceWidth()));
        if (SearchModeBox.Items[0] is ComboBoxItem discoverModeItem)
        {
            discoverModeItem.Content = AppText.Get("Library.SearchModeDiscover");
        }

        if (SearchModeBox.Items[1] is ComboBoxItem libraryModeItem)
        {
            libraryModeItem.Content = AppText.Get("Library.SearchModeLibrary");
        }

        RunSearchButton.Content = AppText.Get("Library.SearchButton");
        ResetFiltersButton.Content = AppText.Get("Library.ResetButton");
        AdvancedFiltersToggleButton.Content = AppText.Get("Library.MoreFiltersButton");
        AdvancedFiltersTitleText.Text = AppText.Get("Library.AdvancedFiltersTitle");
        AdvancedFiltersDescriptionText.Text = AppText.Get("Library.AdvancedFiltersDescription");
        GenreBox.Header = AppText.Get("Library.GenreHeader");
        if (GenreBox.Items[0] is ComboBoxItem anyGenreItem)
        {
            anyGenreItem.Content = AppText.Get("Library.AnyGenre");
        }
        LocalizeTaggedComboItems(GenreBox, CatalogText.GetGenreLabel);

        TitleTypeBox.Header = AppText.Get("Library.TitleTypeHeader");
        if (TitleTypeBox.Items[0] is ComboBoxItem anyTypeItem)
        {
            anyTypeItem.Content = AppText.Get("Library.AnyType");
        }
        LocalizeTaggedComboItems(TitleTypeBox, CatalogText.GetTitleTypeLabel);

        ChartBox.Header = AppText.Get("Library.ChartHeader");
        if (ChartBox.Items[0] is ComboBoxItem anyChartItem)
        {
            anyChartItem.Content = AppText.Get("Library.AnyChart");
        }
        LocalizeTaggedComboItems(ChartBox, CatalogText.GetChartLabel);

        MinYearBox.Header = AppText.Get("Library.MinYearHeader");
        MaxYearBox.Header = AppText.Get("Library.MaxYearHeader");
        MinRatingBox.Header = AppText.Get("Library.MinRatingHeader");
        MaxRatingBox.Header = AppText.Get("Library.MaxRatingHeader");
        ReviewKeywordBox.Header = AppText.Get("Library.ReviewKeywordHeader");
        ReviewKeywordBox.PlaceholderText = AppText.Get("Library.ReviewKeywordPlaceholder");
        ResultsTitleText.Text = AppText.Get("Library.ResultsTitle");

        AutomationProperties.SetName(SearchBox, SearchBox.PlaceholderText);
        AutomationProperties.SetName(SearchModeBox, $"{AppText.Get("Library.SearchModeDiscover")} | {AppText.Get("Library.SearchModeLibrary")}");
        AutomationProperties.SetName(RunSearchButton, RunSearchButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(ResetFiltersButton, ResetFiltersButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(AdvancedFiltersToggleButton, AdvancedFiltersToggleButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(GenreBox, GenreBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(TitleTypeBox, TitleTypeBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(ChartBox, ChartBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(MinYearBox, MinYearBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(MaxYearBox, MaxYearBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(MinRatingBox, MinRatingBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(MaxRatingBox, MaxRatingBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(ReviewKeywordBox, ReviewKeywordBox.Header?.ToString() ?? string.Empty);
        AutomationProperties.SetName(ResultsListView, ResultsTitleText.Text);

        SyncSearchModeSelection();
        SyncLibraryFilterSelections();
    }

    private void UpdateSearchBoxPlaceholder(double controlWidth)
    {
        var placeholderKey = controlWidth > 0 && controlWidth < CompactSearchPlaceholderWidth
            ? "Library.SearchPlaceholderCompact"
            : "Library.SearchPlaceholder";

        SearchBox.PlaceholderText = AppText.Get(placeholderKey);
        AutomationProperties.SetName(SearchBox, SearchBox.PlaceholderText);
    }

    private static void LocalizeTaggedComboItems(ComboBox comboBox, Func<string?, string> map)
    {
        foreach (var item in comboBox.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is not string tag || string.IsNullOrWhiteSpace(tag))
            {
                continue;
            }

            item.Content = map(tag);
        }
    }

    private void SyncSearchModeSelection()
    {
        suppressSearchModeChange = true;
        SearchModeBox.SelectedIndex = ViewModel.SelectedSearchMode == SearchMode.Discover ? 0 : 1;
        suppressSearchModeChange = false;
    }

    private void SyncLibraryFilterSelections()
    {
        SyncTaggedSelection(GenreBox, ViewModel.Genre);
        SyncTaggedSelection(TitleTypeBox, ViewModel.TitleType);
        SyncTaggedSelection(ChartBox, ViewModel.Chart);
    }

    private static void SyncTaggedSelection(ComboBox comboBox, string? value)
    {
        var normalizedValue = string.IsNullOrWhiteSpace(value) ? string.Empty : value;
        var selectedIndex = 0;
        for (var index = 0; index < comboBox.Items.Count; index++)
        {
            if (comboBox.Items[index] is not ComboBoxItem item)
            {
                continue;
            }

            var itemTag = item.Tag?.ToString() ?? string.Empty;
            if (!string.Equals(itemTag, normalizedValue, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            selectedIndex = index;
            break;
        }

        comboBox.SelectedIndex = selectedIndex;
    }
}
