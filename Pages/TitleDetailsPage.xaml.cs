using Windows.System;
using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Core.Models;
using Microsoft.UI.Xaml.Automation;

namespace ImdbAiDesktop.Pages;

public sealed partial class TitleDetailsPage : Page
{
    private const string RequestedAutomationTabEnvironmentVariable = "IMDB_AI_DESKTOP_TITLE_DETAILS_TAB";
    private bool suppressAskModeSelection;
    private bool suppressSortSelection;
    private bool? topReviewExpanderPreference;
    private bool updatingTopReviewExpanderState;

    public TitleDetailsPage()
    {
        ViewModel = App.GetService<TitleDetailsViewModel>();
        InitializeComponent();
        ApplyLocalizedText();
        DataContext = ViewModel;
        SizeChanged += TitleDetailsPage_SizeChanged;
        TopReviewExpander.Expanding += TopReviewExpander_Expanding;
        TopReviewExpander.Collapsed += TopReviewExpander_Collapsed;
    }

    public TitleDetailsViewModel ViewModel { get; }

    public async Task LoadTitleAsync(string titleId)
    {
        await ViewModel.LoadAsync(titleId);
        topReviewExpanderPreference = null;

        SyncReviewSortSelection();
        SyncAskModeSelection();
        ReviewSearchBox.Text = ViewModel.ReviewKeyword ?? string.Empty;

        UpdateDetailsVisualState();
        UpdateStatusBar();
        UpdateResponsiveLayout();
        await ApplyRequestedAutomationTabAsync();
    }

    public async Task RunAutomationScenarioAsync(string reviewKeyword)
    {
        if (string.IsNullOrWhiteSpace(ViewModel.CurrentTitleId))
        {
            throw new InvalidOperationException("Title details automation requires a loaded title id.");
        }

        ReviewSearchBox.Text = reviewKeyword;
        ViewModel.SelectedReviewSort = ReviewSortOption.SubmissionDateDescending;
        SyncReviewSortSelection();
        await ApplyReviewFilterAsync();
        await ViewModel.RefreshReviewsQuickAsync();

        ViewModel.AskQuestion = BuildPresetQuestion("rating_vs_reviews");
        await ViewModel.AskAsync();

        UpdateDetailsVisualState();
        UpdateStatusBar();
        await ApplyRequestedAutomationTabAsync();

        if (ViewModel.Details is null)
        {
            throw new InvalidOperationException("Title details did not load during automation.");
        }

        if (!ViewModel.HasAskAnswer)
        {
            throw new InvalidOperationException("Ask workspace did not generate an answer during automation.");
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        NavigationCoordinator.GoBack();
    }

    private async void OpenImdb_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ViewModel.CurrentTitleId))
        {
            return;
        }

        var launched = await Launcher.LaunchUriAsync(new Uri($"https://www.imdb.com/title/{ViewModel.CurrentTitleId}/"));
        ViewModel.StatusMessage = launched
            ? AppText.Get("TitleDetails.ImdbOpened")
            : AppText.Get("TitleDetails.ImdbOpenFailed");
        UpdateStatusBar();
    }

    private async void RefreshTitle_Click(object sender, RoutedEventArgs e)
    {
        var refreshTask = ViewModel.RefreshTitleAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        await refreshTask;
        UpdateDetailsVisualState();
        UpdateStatusBar();
    }

    private async void RefreshReviews_Click(SplitButton sender, SplitButtonClickEventArgs args)
    {
        var refreshTask = ViewModel.RefreshReviewsQuickAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        await refreshTask;
        UpdateDetailsVisualState();
        UpdateStatusBar();
    }

    private async void RefreshReviewsQuick_Click(object sender, RoutedEventArgs e)
    {
        var refreshTask = ViewModel.RefreshReviewsQuickAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        await refreshTask;
        UpdateDetailsVisualState();
        UpdateStatusBar();
    }

    private async void RefreshReviewsDeep_Click(object sender, RoutedEventArgs e)
    {
        var refreshTask = ViewModel.RefreshReviewsDeepAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        await refreshTask;
        UpdateDetailsVisualState();
        UpdateStatusBar();
    }

    private async void DeleteLocalData_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Details is null)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = AppText.Get("TitleDetails.DeleteLocalDialogTitle"),
            Content = AppText.Format("TitleDetails.DeleteLocalDialogContent", ViewModel.Details.Summary.Title),
            PrimaryButtonText = AppText.Get("TitleDetails.DeleteLocalDialogPrimary"),
            CloseButtonText = AppText.Get("TitleDetails.DeleteLocalDialogCancel"),
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var deleteResult = await ViewModel.DeleteLocalDataAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        if (deleteResult?.HadLocalData == true)
        {
            NavigationCoordinator.GoBack();
        }
    }

    private async void ContinueHelpfulImport_Click(object sender, RoutedEventArgs e)
    {
        var refreshTask = ViewModel.ContinueHelpfulReviewImportAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        await refreshTask;
        UpdateDetailsVisualState();
        UpdateStatusBar();
    }

    private async void ImportAllReviews_Click(object sender, RoutedEventArgs e)
    {
        var importTask = ViewModel.ImportAllReviewsAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        await importTask;
        UpdateDetailsVisualState();
        UpdateStatusBar();
    }

    private void OverviewHelpButton_Click(object sender, RoutedEventArgs e)
    {
        OverviewHelpTip.IsOpen = true;
    }

    private void OverviewHelpTip_ActionButtonClick(TeachingTip sender, object args)
    {
        sender.IsOpen = false;
    }

    private void AskHelpButton_Click(object sender, RoutedEventArgs e)
    {
        AskHelpTip.IsOpen = true;
    }

    private void AskHelpTip_ActionButtonClick(TeachingTip sender, object args)
    {
        sender.IsOpen = false;
    }

    private async void AskActionButton_Click(SplitButton sender, SplitButtonClickEventArgs args)
    {
        await RunAskWorkflowAsync();
    }

    private async void AskPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem item)
        {
            return;
        }

        var presetKey = item.Tag?.ToString();
        ViewModel.AskQuestion = BuildPresetQuestion(presetKey);
        AskQuestionBox.Text = ViewModel.AskQuestion;
        await RunAskWorkflowAsync();
    }

    private void ResetAskQuestion_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.AskQuestion = BuildPresetQuestion(null);
        AskQuestionBox.Text = ViewModel.AskQuestion;
        UpdateDetailsVisualState();
    }

    private void StartNewAskThread_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.StartNewAskThread();
        AskQuestionBox.Text = ViewModel.AskQuestion;
        UpdateDetailsVisualState();
        UpdateStatusBar();
    }

    private async void ReviewSearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        await ApplyReviewFilterAsync();
    }

    private async void ApplyFilter_Click(object sender, RoutedEventArgs e)
    {
        await ApplyReviewFilterAsync();
    }

    private async void SortBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressSortSelection)
        {
            return;
        }

        ViewModel.SelectedReviewSort = GetSelectedReviewSortFromIndex(SortBox.SelectedIndex);

        if (!string.IsNullOrWhiteSpace(ViewModel.CurrentTitleId))
        {
            await ViewModel.ApplyReviewFilterAsync(refreshSource: true);
            UpdateDetailsVisualState();
            UpdateStatusBar();
            UpdateResponsiveLayout();
        }
    }

    private void AskModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressAskModeSelection)
        {
            return;
        }

        if (AskModeBox.SelectedItem is AskProfileDefinition profile)
        {
            ViewModel.SelectedAskProfile = profile.Profile;
        }
    }

    private async Task ApplyReviewFilterAsync()
    {
        ViewModel.ReviewKeyword = string.IsNullOrWhiteSpace(ReviewSearchBox.Text) ? null : ReviewSearchBox.Text.Trim();
        await ViewModel.ApplyReviewFilterAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        UpdateResponsiveLayout();
    }

    private async Task RunAskWorkflowAsync()
    {
        SyncAskQuestionFromEditor();
        var askTask = ViewModel.AskAsync();
        UpdateDetailsVisualState();
        UpdateStatusBar();
        UpdateResponsiveLayout();
        await askTask;
        UpdateDetailsVisualState();
        UpdateStatusBar();
        UpdateResponsiveLayout();
        await ApplyRequestedAutomationTabAsync();
    }

    private void SyncAskQuestionFromEditor()
    {
        ViewModel.AskQuestion = AskQuestionBox.Text;
    }

    private string BuildPresetQuestion(string? presetKey)
    {
        var title = ViewModel.Details?.Summary.Title ?? AppText.Get("TitleDetails.ThisTitleFallback");
        return presetKey switch
        {
            "rating_vs_reviews" => AppText.Format("TitleDetails.PresetRatingVsReviews", title),
            "why_positive_or_negative" => AppText.Format("TitleDetails.PresetLikeDislike", title),
            "consensus_mismatch" => AppText.Format("TitleDetails.PresetConsensusMismatch", title),
            _ => AppText.Format("TitleDetails.PresetDefault", title),
        };
    }

    private void TitleDetailsPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout();
    }

    private void UpdateDetailsVisualState()
    {
        var hasDetails = ViewModel.Details is not null;
        var isAskBusy = ViewModel.IsAskBusy;
        var canRefreshCorpus = ViewModel.CanRefreshReviewCorpus;
        AutomationProperties.SetName(AskActionButton, ViewModel.AskActionButtonText);
        MissingDetailsText.Visibility = hasDetails ? Visibility.Collapsed : Visibility.Visible;
        MissingDetailsText.Text = AppText.Get("TitleDetails.MissingDetails");
        DeleteLocalDataButton.IsEnabled = hasDetails && !ViewModel.IsBusy && !isAskBusy;
        RefreshReviewsSplitButton.IsEnabled = canRefreshCorpus;
        RefreshReviewsQuickMenuItem.IsEnabled = canRefreshCorpus;
        RefreshReviewsDeepMenuItem.IsEnabled = canRefreshCorpus;
        ContinueHelpfulImportMenuItem.IsEnabled = canRefreshCorpus;
        ImportAllReviewsMenuItem.IsEnabled = canRefreshCorpus;

        AskConversationBorder.Visibility = ViewModel.HasAskConversation ? Visibility.Visible : Visibility.Collapsed;
        AskEmptyStateText.Visibility = ViewModel.HasAskConversation || ViewModel.AskEvidence.Count > 0 || isAskBusy
            ? Visibility.Collapsed
            : Visibility.Visible;
        AskEvidenceBorder.Visibility = ViewModel.AskEvidence.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        AskEvidenceListView.Visibility = ViewModel.AskEvidence.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        AskBusyOverlay.Visibility = isAskBusy ? Visibility.Visible : Visibility.Collapsed;
        AskResultsStackPanel.Opacity = isAskBusy && (ViewModel.HasAskConversation || ViewModel.AskEvidence.Count > 0) ? 0.58 : 1.0;
        AskResultsStackPanel.IsHitTestVisible = !isAskBusy;

        if (ViewModel.Reviews.Count == 0)
        {
            SetTopReviewExpanderState(false);
            topReviewExpanderPreference = null;
            return;
        }

        if (topReviewExpanderPreference is null)
        {
            SetTopReviewExpanderState(ActualWidth >= 1180);
        }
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
        var useSplitWorkspace = ActualWidth >= 1120;
        DetailsWorkspaceGrid.ColumnDefinitions[0].Width = useSplitWorkspace ? new GridLength(420) : new GridLength(1, GridUnitType.Star);
        DetailsWorkspaceGrid.ColumnDefinitions[1].Width = useSplitWorkspace ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        DetailsWorkspaceGrid.RowDefinitions[0].Height = useSplitWorkspace ? new GridLength(1, GridUnitType.Star) : new GridLength(0.95, GridUnitType.Star);
        DetailsWorkspaceGrid.RowDefinitions[1].Height = useSplitWorkspace ? new GridLength(0) : new GridLength(1.15, GridUnitType.Star);

        Grid.SetRow(OverviewPane, 0);
        Grid.SetColumn(OverviewPane, 0);
        Grid.SetRow(ResearchPane, useSplitWorkspace ? 0 : 1);
        Grid.SetColumn(ResearchPane, useSplitWorkspace ? 1 : 0);

        PosterPanel.Width = useSplitWorkspace ? 220 : 180;
        PosterPanel.MinHeight = useSplitWorkspace ? 320 : 260;

        var overviewWidth = OverviewPane.ActualWidth > 0 ? OverviewPane.ActualWidth : ActualWidth;
        var stackedOverviewMetrics = overviewWidth < 520;
        ApplyOverviewHeaderLayout(overviewWidth < 620);
        ApplyOverviewMetricLayout(stackedOverviewMetrics);

        var researchWidth = ResearchPane.ActualWidth > 0 ? ResearchPane.ActualWidth : ActualWidth;
        var compactResearch = researchWidth < 860;
        var compactAskComposer = researchWidth < 760;

        ApplyReviewToolbarLayout(researchWidth);
        ApplyRatingIntelligenceLayout(compactResearch);
        ApplyAskHeaderLayout(researchWidth < 980);
        ApplyAskComposerLayout(compactAskComposer);
    }

    private void ApplyReviewToolbarLayout(double researchWidth)
    {
        if (researchWidth >= 960)
        {
            ReviewToolbarColumn0.Width = new GridLength(1, GridUnitType.Star);
            ReviewToolbarColumn1.Width = new GridLength(180);
            ReviewToolbarColumn2.Width = GridLength.Auto;

            SetGridPosition(ReviewSearchBox, 0, 0, 1);
            SetGridPosition(SortBox, 0, 1, 1);
            SetGridPosition(ApplyFilterButton, 0, 2, 1);
            ApplyFilterButton.HorizontalAlignment = HorizontalAlignment.Left;
            return;
        }

        if (researchWidth >= 680)
        {
            ReviewToolbarColumn0.Width = new GridLength(180);
            ReviewToolbarColumn1.Width = new GridLength(1, GridUnitType.Star);
            ReviewToolbarColumn2.Width = GridLength.Auto;

            SetGridPosition(ReviewSearchBox, 0, 0, 3);
            SetGridPosition(SortBox, 1, 0, 1);
            SetGridPosition(ApplyFilterButton, 1, 2, 1);
            ApplyFilterButton.HorizontalAlignment = HorizontalAlignment.Right;
            return;
        }

        ReviewToolbarColumn0.Width = new GridLength(1, GridUnitType.Star);
        ReviewToolbarColumn1.Width = new GridLength(0);
        ReviewToolbarColumn2.Width = new GridLength(0);

        SetGridPosition(ReviewSearchBox, 0, 0, 1);
        SetGridPosition(SortBox, 1, 0, 1);
        SetGridPosition(ApplyFilterButton, 2, 0, 1);
        ApplyFilterButton.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    private async Task ApplyRequestedAutomationTabAsync()
    {
        var requestedTab = Environment.GetEnvironmentVariable(RequestedAutomationTabEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(requestedTab))
        {
            return;
        }

        ResearchTabView.SelectedIndex = requestedTab.Trim().ToLowerInvariant() switch
        {
            "reviews" => 0,
            "rating" or "rating-intelligence" => 1,
            _ => 2,
        };

        ResearchTabView.UpdateLayout();
        UpdateLayout();
        await Task.Delay(120);
        ResearchTabView.UpdateLayout();
    }

    private void ApplyOverviewHeaderLayout(bool compact)
    {
        if (compact)
        {
            SetGridPosition(OverviewHelpButton, 1, 0, 2);
            OverviewHelpButton.HorizontalAlignment = HorizontalAlignment.Left;
            return;
        }

        SetGridPosition(OverviewHelpButton, 0, 1, 1);
        OverviewHelpButton.HorizontalAlignment = HorizontalAlignment.Right;
    }

    private void ApplyAskHeaderLayout(bool compact)
    {
        if (compact)
        {
            SetGridPosition(AskHelpButton, 1, 0, 2);
            AskHelpButton.HorizontalAlignment = HorizontalAlignment.Left;
            return;
        }

        SetGridPosition(AskHelpButton, 0, 1, 1);
        AskHelpButton.HorizontalAlignment = HorizontalAlignment.Right;
    }

    private void TopReviewExpander_Expanding(Expander sender, ExpanderExpandingEventArgs args)
    {
        if (updatingTopReviewExpanderState)
        {
            return;
        }

        topReviewExpanderPreference = true;
    }

    private void TopReviewExpander_Collapsed(Expander sender, ExpanderCollapsedEventArgs args)
    {
        if (updatingTopReviewExpanderState)
        {
            return;
        }

        topReviewExpanderPreference = false;
    }

    private void SetTopReviewExpanderState(bool isExpanded)
    {
        updatingTopReviewExpanderState = true;
        try
        {
            TopReviewExpander.IsExpanded = isExpanded;
        }
        finally
        {
            updatingTopReviewExpanderState = false;
        }
    }

    private void ApplyOverviewMetricLayout(bool stacked)
    {
        if (stacked)
        {
            SetGridPosition(RatingCard, 0, 0, 2);
            SetGridPosition(VotesCard, 1, 0, 2);
            SetGridPosition(ReviewsCountCard, 2, 0, 2);
            SetGridPosition(ReviewAverageCard, 3, 0, 2);
            SetGridPosition(HelpfulnessCard, 4, 0, 2);
            SetGridPosition(RuntimeCard, 5, 0, 2);
            SetGridPosition(ReleaseCard, 6, 0, 2);
            return;
        }

        SetGridPosition(RatingCard, 0, 0);
        SetGridPosition(VotesCard, 0, 1);
        SetGridPosition(ReviewsCountCard, 1, 0);
        SetGridPosition(ReviewAverageCard, 1, 1);
        SetGridPosition(HelpfulnessCard, 2, 0);
        SetGridPosition(RuntimeCard, 2, 1);
        SetGridPosition(ReleaseCard, 3, 0, 2);
    }

    private void ApplyRatingIntelligenceLayout(bool stacked)
    {
        if (stacked)
        {
            SetGridPosition(AudienceSampleCard, 0, 0, 2);
            SetGridPosition(ReviewSignalCard, 1, 0, 2);
            SetGridPosition(ImportedAverageSignalCard, 2, 0, 2);
            SetGridPosition(HelpfulSignalCard, 3, 0, 2);
            return;
        }

        SetGridPosition(AudienceSampleCard, 0, 0);
        SetGridPosition(ReviewSignalCard, 0, 1);
        SetGridPosition(ImportedAverageSignalCard, 1, 0);
        SetGridPosition(HelpfulSignalCard, 1, 1);
    }

    private void ApplyAskComposerLayout(bool compact)
    {
        if (compact)
        {
            SetGridPosition(AskActionButton, 0, 0, 3);
            SetGridPosition(AskNewThreadButton, 1, 0, 3);
            SetGridPosition(AskResetButton, 2, 0, 3);
            AskActionButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            AskNewThreadButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            AskResetButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            return;
        }

        SetGridPosition(AskActionButton, 0, 0);
        SetGridPosition(AskNewThreadButton, 0, 1);
        SetGridPosition(AskResetButton, 0, 2);
        AskActionButton.HorizontalAlignment = HorizontalAlignment.Left;
        AskNewThreadButton.HorizontalAlignment = HorizontalAlignment.Left;
        AskResetButton.HorizontalAlignment = HorizontalAlignment.Left;
    }

    private static int GetSortBoxIndex(ReviewSortOption reviewSort)
    {
        return reviewSort switch
        {
            ReviewSortOption.SubmissionDateDescending => 1,
            ReviewSortOption.AuthorRatingDescending => 2,
            ReviewSortOption.AuthorRatingAscending => 3,
            _ => 0,
        };
    }

    private static ReviewSortOption GetSelectedReviewSortFromIndex(int index)
    {
        return index switch
        {
            1 => ReviewSortOption.SubmissionDateDescending,
            2 => ReviewSortOption.AuthorRatingDescending,
            3 => ReviewSortOption.AuthorRatingAscending,
            _ => ReviewSortOption.HelpfulnessDescending,
        };
    }

    private void SyncReviewSortSelection()
    {
        suppressSortSelection = true;
        SortBox.SelectedIndex = GetSortBoxIndex(ViewModel.SelectedReviewSort);
        suppressSortSelection = false;
    }

    private void SyncAskModeSelection()
    {
        var selectedIndex = 0;
        var askProfiles = ViewModel.AskProfileOptions;
        for (var index = 0; index < askProfiles.Count; index++)
        {
            if (askProfiles[index].Profile != ViewModel.SelectedAskProfile)
            {
                continue;
            }

            selectedIndex = index;
            break;
        }

        suppressAskModeSelection = true;
        AskModeBox.SelectedIndex = selectedIndex;
        suppressAskModeSelection = false;
    }

    private static void SetGridPosition(FrameworkElement element, int row, int column, int columnSpan = 1)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, columnSpan);
    }

    private void ApplyLocalizedText()
    {
        BackButton.Label = AppText.Get("TitleDetails.BackButton");
        OpenImdbButton.Label = AppText.Get("TitleDetails.OpenImdbButton");
        RefreshTitleButton.Label = AppText.Get("TitleDetails.RefreshTitleButton");
        DeleteLocalDataButton.Label = AppText.Get("TitleDetails.DeleteLocalButton");
        RefreshReviewsLabelText.Text = AppText.Get("TitleDetails.RefreshReviewsButton");
        RefreshReviewsQuickMenuItem.Text = AppText.Get("TitleDetails.RefreshReviewsQuick");
        RefreshReviewsDeepMenuItem.Text = AppText.Get("TitleDetails.RefreshReviewsDeep");
        ContinueHelpfulImportMenuItem.Text = AppText.Get("TitleDetails.ContinueHelpfulImport");
        ImportAllReviewsMenuItem.Text = AppText.Get("TitleDetails.ImportAllReviews");

        OverviewTitleText.Text = AppText.Get("TitleDetails.OverviewTitle");
        OverviewDescriptionText.Text = AppText.Get("TitleDetails.OverviewDescription");
        OverviewHelpButton.Content = AppText.Get("TitleDetails.OverviewHelpButton");
        OverviewHelpTip.Title = AppText.Get("TitleDetails.OverviewHelpTitle");
        OverviewHelpTip.Subtitle = AppText.Get("TitleDetails.OverviewHelpSubtitle");
        RatingCaptionText.Text = AppText.Get("TitleDetails.RatingCaption");
        RatingDescriptionText.Text = AppText.Get("TitleDetails.RatingDescription");
        VoteCountCaptionText.Text = AppText.Get("TitleDetails.VoteCountCaption");
        VoteCountDescriptionText.Text = AppText.Get("TitleDetails.VoteCountDescription");
        RatingSnapshotCaptionText.Text = AppText.Get("TitleDetails.RatingSnapshotCaption");
        OverviewHelpTip.ActionButtonContent = AppText.Get("TitleDetails.HelpAction");
        OverviewHelpTip.CloseButtonContent = AppText.Get("TitleDetails.CloseButton");
        OverviewReviewCoverageCaptionText.Text = AppText.Get("TitleDetails.ReviewCoverageCaption");
        OverviewReviewAverageCaptionText.Text = AppText.Get("TitleDetails.ImportedAverageCaption");
        OverviewReviewAverageDescriptionText.Text = AppText.Get("TitleDetails.ImportedAverageDescription");
        OverviewHelpfulVotesCaptionText.Text = AppText.Get("TitleDetails.HelpfulVotesCaption");
        OverviewHelpfulVotesDescriptionText.Text = AppText.Get("TitleDetails.HelpfulVotesOverviewDescription");
        RuntimeCaptionText.Text = AppText.Get("TitleDetails.RuntimeCaption");
        RuntimeDescriptionText.Text = AppText.Get("TitleDetails.RuntimeDescription");
        ReleaseCaptionText.Text = AppText.Get("TitleDetails.ReleaseCaption");
        ReleaseDescriptionText.Text = AppText.Get("TitleDetails.ReleaseDescription");
        PlotCaptionText.Text = AppText.Get("TitleDetails.PlotCaption");

        ReviewsTab.Header = AppText.Get("TitleDetails.ReviewsTab");
        ImportedReviewsTitleText.Text = AppText.Get("TitleDetails.ImportedReviewsTitle");
        ReviewSearchBox.PlaceholderText = AppText.Get("TitleDetails.ReviewSearchPlaceholder");
        if (SortBox.Items[0] is ComboBoxItem helpfulItem)
        {
            helpfulItem.Content = AppText.Get("TitleDetails.SortHelpful");
        }

        if (SortBox.Items[1] is ComboBoxItem newestItem)
        {
            newestItem.Content = AppText.Get("TitleDetails.SortNewest");
        }

        if (SortBox.Items[2] is ComboBoxItem highestItem)
        {
            highestItem.Content = AppText.Get("TitleDetails.SortHighest");
        }

        if (SortBox.Items[3] is ComboBoxItem lowestItem)
        {
            lowestItem.Content = AppText.Get("TitleDetails.SortLowest");
        }

        ApplyFilterButton.Content = AppText.Get("TitleDetails.ApplyFilterButton");

        RatingIntelligenceTab.Header = AppText.Get("TitleDetails.RatingIntelligenceTab");
        InterpretationCaptionText.Text = AppText.Get("TitleDetails.InterpretationCaption");
        AudienceSampleCaptionText.Text = AppText.Get("TitleDetails.AudienceSampleCaption");
        ReviewCoverageCaptionText.Text = AppText.Get("TitleDetails.ReviewCoverageCaption");
        ImportedAverageCaptionText.Text = AppText.Get("TitleDetails.ImportedAverageCaption");
        ImportedAverageDescriptionText.Text = AppText.Get("TitleDetails.ImportedAverageDescription");
        HelpfulVotesCaptionText.Text = AppText.Get("TitleDetails.HelpfulVotesCaption");
        HelpfulVotesDescriptionText.Text = AppText.Get("TitleDetails.HelpfulVotesDescription");
        ConsensusReadCaptionText.Text = AppText.Get("TitleDetails.ConsensusReadCaption");
        TopReviewExpander.Header = AppText.Get("TitleDetails.TopReviewHeader");

        AskTab.Header = AppText.Get("TitleDetails.AskTab");
        AskTitleText.Text = AppText.Get("TitleDetails.AskTitle");
        AskDescriptionText.Text = AppText.Get("TitleDetails.AskDescription");
        AskHelpButton.Content = AppText.Get("TitleDetails.AskHelpButton");
        AskHelpTip.Title = AppText.Get("TitleDetails.AskHelpTitle");
        AskHelpTip.Subtitle = AppText.Get("TitleDetails.AskHelpSubtitle");
        AskHelpTip.ActionButtonContent = AppText.Get("TitleDetails.HelpAction");
        AskHelpTip.CloseButtonContent = AppText.Get("TitleDetails.CloseButton");
        ComposerCaptionText.Text = AppText.Get("TitleDetails.ComposerCaption");
        AskQuestionBox.PlaceholderText = AppText.Get("TitleDetails.AskPlaceholder");
        AskModeCaptionText.Text = AppText.Get("TitleDetails.AskModeCaption");
        AskPresetRatingMenuItem.Text = AppText.Get("TitleDetails.AskPresetRating");
        AskPresetLikeDislikeMenuItem.Text = AppText.Get("TitleDetails.AskPresetLikeDislike");
        AskPresetMismatchMenuItem.Text = AppText.Get("TitleDetails.AskPresetMismatch");
        AskNewThreadButton.Content = AppText.Get("TitleDetails.NewThreadButton");
        AskResetButton.Content = AppText.Get("TitleDetails.ResetPromptButton");
        ExecutionStatusCaptionText.Text = AppText.Get("TitleDetails.ExecutionStatusCaption");
        AskPhaseMetricLabelText.Text = AppText.Get("TitleDetails.AskPhaseMetricLabel");
        AskModeMetricLabelText.Text = AppText.Get("TitleDetails.AskModeMetricLabel");
        AskEngineMetricLabelText.Text = AppText.Get("TitleDetails.AskEngineMetricLabel");
        AskCorpusMetricLabelText.Text = AppText.Get("TitleDetails.AskCorpusMetricLabel");
        AskEvidenceMetricLabelText.Text = AppText.Get("TitleDetails.AskEvidenceMetricLabel");
        AskThreadMetricLabelText.Text = AppText.Get("TitleDetails.AskThreadMetricLabel");
        AskEmptyStateText.Text = AppText.Get("TitleDetails.AskEmptyState");
        ConversationTitleText.Text = AppText.Get("TitleDetails.ConversationTitle");
        EvidencePackTitleText.Text = AppText.Get("TitleDetails.EvidencePackTitle");
        EvidencePackDescriptionText.Text = AppText.Get("TitleDetails.EvidencePackDescription");

        AutomationProperties.SetName(BackButton, BackButton.Label);
        AutomationProperties.SetName(OpenImdbButton, OpenImdbButton.Label);
        AutomationProperties.SetName(RefreshTitleButton, RefreshTitleButton.Label);
        AutomationProperties.SetName(DeleteLocalDataButton, DeleteLocalDataButton.Label);
        AutomationProperties.SetName(ReviewSearchBox, ReviewSearchBox.PlaceholderText);
        AutomationProperties.SetName(SortBox, $"{AppText.Get("TitleDetails.ReviewsTab")} | {AppText.Get("TitleDetails.SortHelpful")}");
        AutomationProperties.SetName(ApplyFilterButton, ApplyFilterButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(AskHelpButton, AskHelpButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(AskQuestionBox, AskQuestionBox.PlaceholderText);
        AutomationProperties.SetName(AskModeBox, AskModeCaptionText.Text);
        AutomationProperties.SetName(AskActionButton, AppText.Get("TitleDetails.AskNowButton"));
        AutomationProperties.SetName(AskNewThreadButton, AskNewThreadButton.Content?.ToString() ?? string.Empty);
        AutomationProperties.SetName(AskResetButton, AskResetButton.Content?.ToString() ?? string.Empty);
    }
}
