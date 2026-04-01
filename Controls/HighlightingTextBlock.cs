using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace ImdbAiDesktop.Controls;

public sealed class HighlightingTextBlock : UserControl
{
    private readonly TextBlock textBlock;

    public static readonly DependencyProperty FullTextProperty =
        DependencyProperty.Register(
            nameof(FullText),
            typeof(string),
            typeof(HighlightingTextBlock),
            new PropertyMetadata(string.Empty, OnHighlightInputChanged));

    public static readonly DependencyProperty HighlightTermProperty =
        DependencyProperty.Register(
            nameof(HighlightTerm),
            typeof(string),
            typeof(HighlightingTextBlock),
            new PropertyMetadata(string.Empty, OnHighlightInputChanged));

    public static readonly DependencyProperty TextWrappingProperty =
        DependencyProperty.Register(
            nameof(TextWrapping),
            typeof(TextWrapping),
            typeof(HighlightingTextBlock),
            new PropertyMetadata(TextWrapping.NoWrap, OnTextWrappingChanged));

    public HighlightingTextBlock()
    {
        textBlock = new TextBlock();
        Content = textBlock;
        RefreshHighlighting();
    }

    public string? FullText
    {
        get => (string?)GetValue(FullTextProperty);
        set => SetValue(FullTextProperty, value);
    }

    public string? HighlightTerm
    {
        get => (string?)GetValue(HighlightTermProperty);
        set => SetValue(HighlightTermProperty, value);
    }

    public TextWrapping TextWrapping
    {
        get => (TextWrapping)GetValue(TextWrappingProperty);
        set => SetValue(TextWrappingProperty, value);
    }

    private static void OnHighlightInputChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        ((HighlightingTextBlock)dependencyObject).RefreshHighlighting();
    }

    private static void OnTextWrappingChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        var control = (HighlightingTextBlock)dependencyObject;
        control.textBlock.TextWrapping = (TextWrapping)args.NewValue;
    }

    private void RefreshHighlighting()
    {
        textBlock.Text = FullText ?? string.Empty;
        textBlock.TextWrapping = TextWrapping;
        textBlock.TextHighlighters.Clear();

        if (string.IsNullOrWhiteSpace(textBlock.Text) || string.IsNullOrWhiteSpace(HighlightTerm))
        {
            return;
        }

        var highlightBrush =
            Application.Current.Resources.TryGetValue("SearchHighlightBrush", out var resource)
                ? resource as Brush
                : Application.Current.Resources.TryGetValue("AccentFillColorSecondaryBrush", out var accentResource)
                    ? accentResource as Brush
                    : null;

        var highlight = new TextHighlighter
        {
            Background = highlightBrush,
        };

        var searchIndex = 0;
        while ((searchIndex = textBlock.Text.IndexOf(HighlightTerm, searchIndex, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            highlight.Ranges.Add(new TextRange
            {
                StartIndex = searchIndex,
                Length = HighlightTerm.Length,
            });
            searchIndex += HighlightTerm.Length;
        }

        if (highlight.Ranges.Count > 0)
        {
            textBlock.TextHighlighters.Add(highlight);
        }
    }
}
