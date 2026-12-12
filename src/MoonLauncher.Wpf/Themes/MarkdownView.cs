using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using MoonLauncher.Core.Content;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Themes
{
    public sealed class MarkdownView : Grid
    {
        private const double OverflowTolerance = 24;
        private const double FadeHeight = 52;
        private const double BlockSpacing = 8;

        public static readonly DependencyProperty MarkdownProperty = DependencyProperty.Register(
            nameof(Markdown), typeof(string), typeof(MarkdownView),
            new FrameworkPropertyMetadata(null, OnMarkdownChanged));

        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(MarkdownView),
            new FrameworkPropertyMetadata(null, OnTextChanged));

        public static readonly DependencyProperty DocumentProperty = DependencyProperty.Register(
            nameof(Document), typeof(MarkdownDocument), typeof(MarkdownView),
            new FrameworkPropertyMetadata(null, OnDocumentChanged));

        public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
            nameof(IsExpanded), typeof(bool), typeof(MarkdownView),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnIsExpandedChanged));

        public static readonly DependencyProperty CollapsedHeightProperty = DependencyProperty.Register(
            nameof(CollapsedHeight), typeof(double), typeof(MarkdownView),
            new FrameworkPropertyMetadata(220d, OnCollapsedHeightChanged));

        public static readonly DependencyProperty LinkCommandProperty = DependencyProperty.Register(
            nameof(LinkCommand), typeof(ICommand), typeof(MarkdownView));

        public static readonly DependencyProperty ToggleLabelProperty = DependencyProperty.Register(
            nameof(ToggleLabel), typeof(string), typeof(MarkdownView),
            new FrameworkPropertyMetadata(null, OnToggleLabelChanged));

        public static readonly DependencyProperty ToggleCommandProperty = DependencyProperty.Register(
            nameof(ToggleCommand), typeof(ICommand), typeof(MarkdownView),
            new FrameworkPropertyMetadata(null, OnToggleCommandChanged));

        private readonly CollapsibleContentPanel _collapsiblePanel;
        private readonly StackPanel _blocksHost;
        private readonly Border _fadeOverlay;
        private readonly Border _toggleBar;
        private readonly Button _toggleButton;
        private readonly TextBlock _toggleText;
        private readonly Path _toggleChevron;
        private MarkdownDocument _document;

        public MarkdownView()
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _blocksHost = new StackPanel();
            _collapsiblePanel = new CollapsibleContentPanel
            {
                ClipToBounds = true,
                CollapsedHeight = CollapsedHeight,
                Content = _blocksHost,
            };
            _collapsiblePanel.OverflowChanged += OnOverflowChanged;

            _fadeOverlay = new Border
            {
                Height = FadeHeight,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };

            var contentLayer = new Grid();
            contentLayer.Children.Add(_collapsiblePanel);
            contentLayer.Children.Add(_fadeOverlay);
            SetRow(contentLayer, 0);
            Children.Add(contentLayer);

            _toggleText = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
            };
            _toggleChevron = new Path
            {
                Width = 11,
                Height = 11,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Data = Geometry.Parse("M213.66,101.66l-80,80a8,8,0,0,1-11.32,0l-80-80A8,8,0,0,1,53.66,90.34L128,164.69l74.34-74.35a8,8,0,0,1,11.32,11.32Z"),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(),
            };

            var toggleContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            toggleContent.Children.Add(_toggleText);
            toggleContent.Children.Add(_toggleChevron);
            _toggleChevron.Margin = new Thickness(6, 0, 0, 0);

            _toggleButton = new Button
            {
                Content = toggleContent,
                HorizontalAlignment = HorizontalAlignment.Left,
                Height = 28,
                MinHeight = 0,
                MinWidth = 0,
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
            };

            _toggleBar = new Border
            {
                Child = _toggleButton,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 10, 0, 0),
                Padding = new Thickness(0, 8, 0, 0),
                BorderThickness = new Thickness(0, 1, 0, 0),
            };
            SetRow(_toggleBar, 1);
            Children.Add(_toggleBar);

            _document = MarkdownParser.Parse(null);
            ApplyToggleTheme();
            UpdateFadeBrush();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        public string Markdown
        {
            get { return (string)GetValue(MarkdownProperty); }
            set { SetValue(MarkdownProperty, value); }
        }

        public string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

        public MarkdownDocument Document
        {
            get { return (MarkdownDocument)GetValue(DocumentProperty); }
            set { SetValue(DocumentProperty, value); }
        }

        public bool IsExpanded
        {
            get { return (bool)GetValue(IsExpandedProperty); }
            set { SetValue(IsExpandedProperty, value); }
        }

        public double CollapsedHeight
        {
            get { return (double)GetValue(CollapsedHeightProperty); }
            set { SetValue(CollapsedHeightProperty, value); }
        }

        public ICommand LinkCommand
        {
            get { return (ICommand)GetValue(LinkCommandProperty); }
            set { SetValue(LinkCommandProperty, value); }
        }

        public string ToggleLabel
        {
            get { return (string)GetValue(ToggleLabelProperty); }
            set { SetValue(ToggleLabelProperty, value); }
        }

        public ICommand ToggleCommand
        {
            get { return (ICommand)GetValue(ToggleCommandProperty); }
            set { SetValue(ToggleCommandProperty, value); }
        }

        private static void OnMarkdownChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var view = (MarkdownView)sender;
            view._document = MarkdownParser.Parse(args.NewValue as string);
            view.RebuildDocument();
        }

        private static void OnTextChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var view = (MarkdownView)sender;
            view._document = MarkdownParser.Parse(args.NewValue as string);
            view.RebuildDocument();
        }

        private static void OnDocumentChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var view = (MarkdownView)sender;
            view._document = args.NewValue as MarkdownDocument ?? MarkdownParser.Parse(null);
            view.RebuildDocument();
        }

        private static void OnIsExpandedChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var view = (MarkdownView)sender;
            view._collapsiblePanel.IsExpanded = (bool)args.NewValue;
            view.SyncCollapseVisuals();
        }

        private static void OnCollapsedHeightChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var view = (MarkdownView)sender;
            view._collapsiblePanel.CollapsedHeight = Math.Max(0, (double)args.NewValue);
            view.SyncCollapseVisuals();
        }

        private static void OnToggleLabelChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var view = (MarkdownView)sender;
            view._toggleText.Text = args.NewValue as string ?? string.Empty;
        }

        private static void OnToggleCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var view = (MarkdownView)sender;
            view._toggleButton.Command = args.NewValue as ICommand;
        }

        private void OnLoaded(object sender, RoutedEventArgs args)
        {
            ThemeTokens.ThemeChanged += OnThemeChanged;
            ApplyTheme();
        }

        private void OnUnloaded(object sender, RoutedEventArgs args)
        {
            ThemeTokens.ThemeChanged -= OnThemeChanged;
        }

        private void OnThemeChanged(object sender, EventArgs args)
        {
            if (Dispatcher.CheckAccess())
            {
                ApplyTheme();
            }
            else
            {
                Dispatcher.BeginInvoke(new Action(ApplyTheme), DispatcherPriority.Render);
            }
        }

        private void ApplyTheme()
        {
            ApplyToggleTheme();
            UpdateFadeBrush();
            RebuildDocument();
        }

        private void ApplyToggleTheme()
        {
            _toggleText.Foreground = CreateBrush(ThemeTokens.ColorAccentText);
            _toggleChevron.Fill = CreateBrush(ThemeTokens.ColorAccentText);
            _toggleButton.Foreground = CreateBrush(ThemeTokens.ColorAccentText);
            _toggleButton.Background = CreateBrush(ThemeTokens.ColorControlHoverTransparent);
            _toggleButton.BorderBrush = CreateBrush(ThemeTokens.ColorBorderTransparent);
            _toggleBar.BorderBrush = CreateBrush(ThemeTokens.ColorLine);
        }

        private void OnOverflowChanged(bool overflowing)
        {
            Dispatcher.BeginInvoke(new Action(SyncCollapseVisuals), DispatcherPriority.Render);
        }

        private void SyncCollapseVisuals()
        {
            bool canCollapse = _collapsiblePanel.IsOverflowing;
            _toggleBar.Visibility = canCollapse ? Visibility.Visible : Visibility.Collapsed;
            _fadeOverlay.Visibility = canCollapse && !IsExpanded ? Visibility.Visible : Visibility.Collapsed;
            var rotate = _toggleChevron.RenderTransform as RotateTransform;
            if (rotate != null)
            {
                rotate.Angle = IsExpanded ? 180 : 0;
            }
        }

        private void UpdateFadeBrush()
        {
            Color surface = ParseColor(ThemeTokens.ColorSurfaceSubtle);
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, surface.R, surface.G, surface.B), 0));
            brush.GradientStops.Add(new GradientStop(surface, 1));
            _fadeOverlay.Background = brush;
        }

        private void RebuildDocument()
        {
            _blocksHost.Children.Clear();
            _collapsiblePanel.ResetOverflow();
            SyncCollapseVisuals();

            if (_document != null)
            {
                for (int i = 0; i < _document.Blocks.Count; i++)
                {
                    FrameworkElement visual = BuildBlock(_document.Blocks[i], i == 0);
                    if (visual == null)
                    {
                        continue;
                    }

                    Thickness margin = visual.Margin;
                    visual.Margin = new Thickness(margin.Left, margin.Top, margin.Right, BlockSpacing);
                    _blocksHost.Children.Add(visual);
                }
            }

            if (_blocksHost.Children.Count > 0)
            {
                FrameworkElement last = (FrameworkElement)_blocksHost.Children[_blocksHost.Children.Count - 1];
                Thickness margin = last.Margin;
                last.Margin = new Thickness(margin.Left, margin.Top, margin.Right, 0);
            }

            _collapsiblePanel.InvalidateMeasure();
        }

        private FrameworkElement BuildBlock(MarkdownBlock block, bool isFirst)
        {
            if (block == null)
            {
                return null;
            }

            switch (block.Kind)
            {
                case MarkdownBlockKind.Heading:
                    return BuildHeading(block, isFirst);
                case MarkdownBlockKind.Paragraph:
                    return BuildRichText(block.Inlines, MarkdownTextStyle.Paragraph);
                case MarkdownBlockKind.BulletList:
                    return BuildList(block.ListItems, false, 1);
                case MarkdownBlockKind.OrderedList:
                    return BuildList(block.ListItems, true, block.OrderedStart);
                case MarkdownBlockKind.Blockquote:
                    return BuildBlockquote(block.Inlines);
                case MarkdownBlockKind.CodeBlock:
                    return BuildCodeBlock(block.Code);
                case MarkdownBlockKind.HorizontalRule:
                    return BuildHorizontalRule();
                case MarkdownBlockKind.Table:
                    return BuildTable(block.TableRows);
                default:
                    return null;
            }
        }

        private FrameworkElement BuildHeading(MarkdownBlock block, bool isFirst)
        {
            MarkdownTextStyle style = block.HeadingLevel <= 1 ? MarkdownTextStyle.Heading1
                : block.HeadingLevel == 2 ? MarkdownTextStyle.Heading2
                : MarkdownTextStyle.Heading3;
            TextBlock text = BuildRichText(block.Inlines, style);
            if (!isFirst)
            {
                text.Margin = new Thickness(0, block.HeadingLevel <= 2 ? 6 : 3, 0, 0);
            }

            if (block.HeadingLevel == 1)
            {
                var wrapper = new Border
                {
                    Child = text,
                    Padding = new Thickness(0, 0, 0, 6),
                    BorderBrush = CreateBrush(ThemeTokens.ColorLine),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                };
                if (!isFirst)
                {
                    wrapper.Margin = new Thickness(0, 6, 0, 0);
                    text.Margin = new Thickness(0);
                }

                return wrapper;
            }

            return text;
        }

        private FrameworkElement BuildList(List<List<MarkdownInline>> items, bool ordered, int start)
        {
            var panel = new StackPanel();
            if (items == null)
            {
                return panel;
            }

            for (int i = 0; i < items.Count; i++)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var marker = new TextBlock
                {
                    Text = ordered ? (start + i) + "." : "•",
                    FontFamily = new FontFamily(ThemeTokens.FontFamilyMono),
                    FontSize = 12,
                    LineHeight = 20,
                    Foreground = CreateBrush(ThemeTokens.ColorTextTertiary),
                    Margin = new Thickness(4, 0, 8, 0),
                };
                TextBlock content = BuildRichText(items[i], MarkdownTextStyle.Paragraph);
                SetColumn(marker, 0);
                SetColumn(content, 1);
                row.Children.Add(marker);
                row.Children.Add(content);
                row.Margin = new Thickness(0, 0, 0, i == items.Count - 1 ? 0 : 4);
                panel.Children.Add(row);
            }

            return panel;
        }

        private FrameworkElement BuildBlockquote(List<MarkdownInline> inlines)
        {
            return new Border
            {
                Padding = new Thickness(12, 8, 12, 8),
                CornerRadius = new CornerRadius(0, 6, 6, 0),
                Background = CreateBrush(ThemeTokens.ColorSurface),
                BorderBrush = CreateBrush(ThemeTokens.ColorAccentBorder),
                BorderThickness = new Thickness(3, 0, 0, 0),
                Child = BuildRichText(inlines, MarkdownTextStyle.Paragraph),
            };
        }

        private FrameworkElement BuildCodeBlock(string code)
        {
            var text = new TextBlock
            {
                Text = code ?? string.Empty,
                FontFamily = new FontFamily(ThemeTokens.FontFamilyMono),
                FontSize = 11.5,
                LineHeight = 18,
                Foreground = CreateBrush(ThemeTokens.ColorLogText),
                TextWrapping = TextWrapping.NoWrap,
            };
            var scroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = text,
            };
            return new Border
            {
                Padding = new Thickness(12, 9, 12, 9),
                CornerRadius = new CornerRadius(6),
                Background = CreateBrush(ThemeTokens.ColorLogBackground),
                BorderBrush = CreateBrush(ThemeTokens.ColorLine),
                BorderThickness = new Thickness(1),
                Child = scroll,
            };
        }

        private static FrameworkElement BuildHorizontalRule()
        {
            return new Border
            {
                Height = 1,
                Margin = new Thickness(0, 4, 0, 4),
                Background = CreateBrush(ThemeTokens.ColorLine),
            };
        }

        private FrameworkElement BuildTable(List<List<List<MarkdownInline>>> rows)
        {
            if (rows == null || rows.Count == 0)
            {
                return null;
            }

            int columnCount = 0;
            for (int r = 0; r < rows.Count; r++)
            {
                if (rows[r] != null && rows[r].Count > columnCount)
                {
                    columnCount = rows[r].Count;
                }
            }

            if (columnCount == 0)
            {
                return null;
            }

            var grid = new Grid();
            for (int c = 0; c < columnCount; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            for (int r = 0; r < rows.Count; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                List<List<MarkdownInline>> rowCells = rows[r] ?? new List<List<MarkdownInline>>();
                for (int c = 0; c < columnCount; c++)
                {
                    List<MarkdownInline> cellInlines = c < rowCells.Count ? rowCells[c] : null;
                    bool last = r == rows.Count - 1 && r != 0;
                    double left = c > 0 ? 1 : 0;
                    double bottom = last ? 0 : 1;
                    var cell = new Border
                    {
                        Padding = new Thickness(10, 7, 10, 7),
                        Background = r == 0 ? CreateBrush(ThemeTokens.ColorSurfaceSubtle) : CreateBrush(ThemeTokens.ColorSurface),
                        BorderBrush = CreateBrush(ThemeTokens.ColorLine),
                        BorderThickness = new Thickness(left, 0, 0, bottom),
                        Child = BuildRichText(cellInlines, r == 0 ? MarkdownTextStyle.TableHeader : MarkdownTextStyle.TableCell),
                    };
                    SetRow(cell, r);
                    SetColumn(cell, c);
                    grid.Children.Add(cell);
                }
            }

            return new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = CreateBrush(ThemeTokens.ColorSurface),
                BorderBrush = CreateBrush(ThemeTokens.ColorLine),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Child = grid,
            };
        }

        private TextBlock BuildRichText(List<MarkdownInline> inlines, MarkdownTextStyle style)
        {
            var textBlock = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            };
            ApplyTextStyle(textBlock, style);

            if (inlines == null || inlines.Count == 0)
            {
                return textBlock;
            }

            for (int i = 0; i < inlines.Count; i++)
            {
                MarkdownInline inline = inlines[i];
                if (inline == null || string.IsNullOrEmpty(inline.Text))
                {
                    continue;
                }

                switch (inline.Kind)
                {
                    case MarkdownInlineKind.Bold:
                        textBlock.Inlines.Add(new Run(inline.Text)
                        {
                            FontWeight = FontWeights.SemiBold,
                            Foreground = CreateBrush(ThemeTokens.ColorTextPrimary),
                        });
                        break;
                    case MarkdownInlineKind.Italic:
                        textBlock.Inlines.Add(new Run(inline.Text) { FontStyle = FontStyles.Italic });
                        break;
                    case MarkdownInlineKind.BoldItalic:
                        textBlock.Inlines.Add(new Run(inline.Text)
                        {
                            FontWeight = FontWeights.SemiBold,
                            FontStyle = FontStyles.Italic,
                            Foreground = CreateBrush(ThemeTokens.ColorTextPrimary),
                        });
                        break;
                    case MarkdownInlineKind.Strikethrough:
                        var strike = new Span { TextDecorations = TextDecorations.Strikethrough };
                        strike.Inlines.Add(new Run(inline.Text));
                        textBlock.Inlines.Add(strike);
                        break;
                    case MarkdownInlineKind.Code:
                        var codeChip = new Border
                        {
                            Padding = new Thickness(5, 1, 5, 1),
                            Margin = new Thickness(1, 0, 1, 0),
                            CornerRadius = new CornerRadius(4),
                            Background = CreateBrush(ThemeTokens.ColorSurface),
                            BorderBrush = CreateBrush(ThemeTokens.ColorLine),
                            BorderThickness = new Thickness(1),
                            Child = new TextBlock
                            {
                                Text = inline.Text,
                                FontFamily = new FontFamily(ThemeTokens.FontFamilyMono),
                                FontSize = 11.5,
                                Foreground = CreateBrush(ThemeTokens.ColorTextPrimary),
                            },
                        };
                        textBlock.Inlines.Add(new InlineUIContainer(codeChip) { BaselineAlignment = BaselineAlignment.Center });
                        break;
                    case MarkdownInlineKind.Link:
                        if (IsSafeHttpUrl(inline.Url))
                        {
                            textBlock.Inlines.Add(BuildLink(inline.Text, inline.Url.Trim()));
                        }
                        else
                        {
                            textBlock.Inlines.Add(new Run(inline.Text));
                        }
                        break;
                    default:
                        textBlock.Inlines.Add(new Run(inline.Text));
                        break;
                }
            }

            return textBlock;
        }

        private Inline BuildLink(string label, string url)
        {
            var link = new Hyperlink(new Run(label))
            {
                NavigateUri = new Uri(url, UriKind.Absolute),
                Foreground = CreateBrush(ThemeTokens.ColorAccentText),
                FontWeight = FontWeights.Medium,
                TextDecorations = TextDecorations.Underline,
                Cursor = Cursors.Hand,
            };
            ToolTipService.SetToolTip(link, url);
            link.RequestNavigate += OnLinkRequestNavigate;
            return link;
        }

        private void OnLinkRequestNavigate(object sender, RequestNavigateEventArgs args)
        {
            args.Handled = true;
            string url = args.Uri == null ? null : args.Uri.OriginalString;
            if (!IsSafeHttpUrl(url))
            {
                return;
            }

            ICommand command = LinkCommand;
            if (command != null && command.CanExecute(url))
            {
                command.Execute(url);
            }
        }

        private static bool IsSafeHttpUrl(string url)
        {
            Uri parsed;
            return !string.IsNullOrWhiteSpace(url)
                && Uri.TryCreate(url.Trim(), UriKind.Absolute, out parsed)
                && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps);
        }

        private static void ApplyTextStyle(TextBlock textBlock, MarkdownTextStyle style)
        {
            switch (style)
            {
                case MarkdownTextStyle.Heading1:
                    textBlock.FontSize = 16;
                    textBlock.LineHeight = 23;
                    textBlock.FontWeight = FontWeights.SemiBold;
                    textBlock.Foreground = CreateBrush(ThemeTokens.ColorTextPrimary);
                    break;
                case MarkdownTextStyle.Heading2:
                    textBlock.FontSize = 14.5;
                    textBlock.LineHeight = 21;
                    textBlock.FontWeight = FontWeights.SemiBold;
                    textBlock.Foreground = CreateBrush(ThemeTokens.ColorTextPrimary);
                    break;
                case MarkdownTextStyle.Heading3:
                    textBlock.FontSize = 13;
                    textBlock.LineHeight = 20;
                    textBlock.FontWeight = FontWeights.SemiBold;
                    textBlock.Foreground = CreateBrush(ThemeTokens.ColorTextPrimary);
                    break;
                case MarkdownTextStyle.TableHeader:
                    textBlock.FontSize = 12;
                    textBlock.FontWeight = FontWeights.SemiBold;
                    textBlock.Foreground = CreateBrush(ThemeTokens.ColorTextPrimary);
                    break;
                case MarkdownTextStyle.TableCell:
                    textBlock.FontSize = 12;
                    textBlock.LineHeight = 18;
                    textBlock.Foreground = CreateBrush(ThemeTokens.ColorTextSecondary);
                    break;
                default:
                    textBlock.FontSize = 12.5;
                    textBlock.LineHeight = 20;
                    textBlock.Foreground = CreateBrush(ThemeTokens.ColorTextSecondary);
                    break;
            }
        }

        private static SolidColorBrush CreateBrush(string value)
        {
            return new SolidColorBrush(ParseColor(value));
        }

        private static Color ParseColor(string value)
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }

        private enum MarkdownTextStyle
        {
            Paragraph,
            Heading1,
            Heading2,
            Heading3,
            TableHeader,
            TableCell,
        }

        private sealed class CollapsibleContentPanel : Panel
        {
            private bool _isExpanded;
            private double _collapsedHeight = 220;
            private bool _isOverflowing;
            private bool _hasNotified;
            private double _naturalHeight;

            public event Action<bool> OverflowChanged;

            public UIElement Content
            {
                get { return Children.Count == 0 ? null : Children[0]; }
                set
                {
                    Children.Clear();
                    if (value != null)
                    {
                        Children.Add(value);
                    }
                }
            }

            public bool IsOverflowing
            {
                get { return _isOverflowing; }
            }

            public bool IsExpanded
            {
                get { return _isExpanded; }
                set
                {
                    if (_isExpanded == value)
                    {
                        return;
                    }

                    _isExpanded = value;
                    InvalidateMeasure();
                }
            }

            public double CollapsedHeight
            {
                get { return _collapsedHeight; }
                set
                {
                    if (Math.Abs(_collapsedHeight - value) < 0.5)
                    {
                        return;
                    }

                    _collapsedHeight = value;
                    InvalidateMeasure();
                }
            }

            public void ResetOverflow()
            {
                _isOverflowing = false;
                _hasNotified = false;
                _naturalHeight = 0;
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                if (Children.Count == 0)
                {
                    UpdateOverflow(false);
                    _naturalHeight = 0;
                    return new Size(0, 0);
                }

                UIElement child = Children[0];
                child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
                Size desired = child.DesiredSize;
                _naturalHeight = desired.Height;
                bool overflowing = _naturalHeight > _collapsedHeight + OverflowTolerance;
                UpdateOverflow(overflowing);

                double height = _isExpanded || !overflowing
                    ? _naturalHeight
                    : Math.Min(_naturalHeight, _collapsedHeight);
                return new Size(desired.Width, height);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                if (Children.Count > 0)
                {
                    double arrangeHeight = Math.Max(finalSize.Height, _naturalHeight);
                    Children[0].Arrange(new Rect(0, 0, finalSize.Width, arrangeHeight));
                }

                return finalSize;
            }

            private void UpdateOverflow(bool overflowing)
            {
                if (_hasNotified && _isOverflowing == overflowing)
                {
                    return;
                }

                _isOverflowing = overflowing;
                _hasNotified = true;
                Action<bool> handler = OverflowChanged;
                if (handler != null)
                {
                    handler(overflowing);
                }
            }
        }
    }
}
