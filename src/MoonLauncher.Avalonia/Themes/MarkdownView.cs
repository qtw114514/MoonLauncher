using System;
using System.Collections.Generic;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MoonLauncher.Core.Content;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Themes
{
    public sealed class MarkdownView : Grid
    {
        private const double OverflowTolerance = 24;

        public static readonly StyledProperty<string> MarkdownProperty =
            AvaloniaProperty.Register<MarkdownView, string>(nameof(Markdown));

        public static readonly StyledProperty<bool> IsExpandedProperty =
            AvaloniaProperty.Register<MarkdownView, bool>(nameof(IsExpanded));

        public static readonly StyledProperty<double> CollapsedHeightProperty =
            AvaloniaProperty.Register<MarkdownView, double>(nameof(CollapsedHeight), 220);

        public static readonly StyledProperty<ICommand> LinkCommandProperty =
            AvaloniaProperty.Register<MarkdownView, ICommand>(nameof(LinkCommand));

        public static readonly StyledProperty<string> ToggleLabelProperty =
            AvaloniaProperty.Register<MarkdownView, string>(nameof(ToggleLabel));

        public static readonly StyledProperty<ICommand> ToggleCommandProperty =
            AvaloniaProperty.Register<MarkdownView, ICommand>(nameof(ToggleCommand));

        private readonly CollapsibleContentPanel _collapsiblePanel;
        private readonly StackPanel _blocksHost;
        private readonly Border _fadeOverlay;
        private readonly Border _toggleBar;
        private readonly Button _toggleButton;
        private readonly TextBlock _toggleText;
        private readonly Path _toggleChevron;

        public MarkdownView()
        {
            RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            _blocksHost = new StackPanel
            {
                Spacing = 8,
            };

            _collapsiblePanel = new CollapsibleContentPanel
            {
                ClipToBounds = true,
                CollapsedHeight = CollapsedHeight,
            };
            _collapsiblePanel.Children.Add(_blocksHost);
            _collapsiblePanel.OverflowChanged += OnOverflowChanged;

            _fadeOverlay = new Border
            {
                Height = 52,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
                IsVisible = false,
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
                Classes = { "md-toggle-chevron" },
                Width = 11,
                Height = 11,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _toggleChevron.Bind(Path.DataProperty, this.GetResourceObservable("Icon.CaretDown"));
            _toggleChevron.Bind(Shape.FillProperty, this.GetResourceObservable("Brush.AccentText"));

            var toggleContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
            };
            toggleContent.Children.Add(_toggleText);
            toggleContent.Children.Add(_toggleChevron);

            _toggleButton = new Button
            {
                Classes = { "md-toggle" },
                Content = toggleContent,
                HorizontalAlignment = HorizontalAlignment.Left,
            };

            _toggleBar = new Border
            {
                Classes = { "md-toggle-bar" },
                Child = _toggleButton,
                IsVisible = false,
            };
            SetRow(_toggleBar, 1);
            Children.Add(_toggleBar);

            UpdateFadeBrush();
        }

        public string Markdown
        {
            get { return GetValue(MarkdownProperty); }
            set { SetValue(MarkdownProperty, value); }
        }

        public bool IsExpanded
        {
            get { return GetValue(IsExpandedProperty); }
            set { SetValue(IsExpandedProperty, value); }
        }

        public double CollapsedHeight
        {
            get { return GetValue(CollapsedHeightProperty); }
            set { SetValue(CollapsedHeightProperty, value); }
        }

        public ICommand LinkCommand
        {
            get { return GetValue(LinkCommandProperty); }
            set { SetValue(LinkCommandProperty, value); }
        }

        public string ToggleLabel
        {
            get { return GetValue(ToggleLabelProperty); }
            set { SetValue(ToggleLabelProperty, value); }
        }

        public ICommand ToggleCommand
        {
            get { return GetValue(ToggleCommandProperty); }
            set { SetValue(ToggleCommandProperty, value); }
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            ThemeTokens.ThemeChanged += OnThemeChanged;
            UpdateFadeBrush();
            SyncCollapseVisuals();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            ThemeTokens.ThemeChanged -= OnThemeChanged;
            base.OnDetachedFromVisualTree(e);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == MarkdownProperty)
            {
                RebuildBlocks(change.NewValue as string);
            }
            else if (change.Property == IsExpandedProperty)
            {
                _collapsiblePanel.IsExpanded = IsExpanded;
                SyncCollapseVisuals();
            }
            else if (change.Property == CollapsedHeightProperty)
            {
                _collapsiblePanel.CollapsedHeight = CollapsedHeight;
            }
            else if (change.Property == ToggleLabelProperty)
            {
                _toggleText.Text = ToggleLabel ?? string.Empty;
            }
            else if (change.Property == ToggleCommandProperty)
            {
                _toggleButton.Command = ToggleCommand;
            }
        }

        private void OnThemeChanged(object sender, EventArgs args)
        {
            Dispatcher.UIThread.Post(UpdateFadeBrush);
        }

        private void OnOverflowChanged(bool overflowing)
        {
            Dispatcher.UIThread.Post(SyncCollapseVisuals, DispatcherPriority.Render);
        }

        private void SyncCollapseVisuals()
        {
            bool canCollapse = _collapsiblePanel.IsOverflowing;
            _toggleBar.IsVisible = canCollapse;
            _fadeOverlay.IsVisible = canCollapse && !IsExpanded;
            _toggleChevron.Classes.Set("open", IsExpanded);
        }

        private void UpdateFadeBrush()
        {
            Color surface = Color.Parse(ThemeTokens.ColorSurfaceSubtle);
            Color transparent = Color.FromArgb(0, surface.R, surface.G, surface.B);
            _fadeOverlay.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(transparent, 0),
                    new GradientStop(surface, 1),
                },
            };
        }

        private void RebuildBlocks(string source)
        {
            _blocksHost.Children.Clear();
            _collapsiblePanel.ResetOverflow();
            SyncCollapseVisuals();

            MarkdownDocument document = MarkdownParser.Parse(source);
            for (int i = 0; i < document.Blocks.Count; i++)
            {
                Control visual = BuildBlock(document.Blocks[i], i == 0);
                if (visual != null)
                {
                    _blocksHost.Children.Add(visual);
                }
            }

            _collapsiblePanel.InvalidateMeasure();
        }

        private Control BuildBlock(MarkdownBlock block, bool isFirst)
        {
            switch (block.Kind)
            {
                case MarkdownBlockKind.Heading:
                    return BuildHeading(block, isFirst);
                case MarkdownBlockKind.Paragraph:
                    return BuildRichText(block.Inlines, "md-paragraph");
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

        private Control BuildHeading(MarkdownBlock block, bool isFirst)
        {
            string levelClass = block.HeadingLevel <= 1 ? "md-h1"
                : block.HeadingLevel == 2 ? "md-h2"
                : "md-h3";
            SelectableTextBlock text = BuildRichText(block.Inlines, levelClass);
            if (!isFirst)
            {
                text.Margin = new Thickness(0, block.HeadingLevel <= 2 ? 6 : 3, 0, 0);
            }

            if (block.HeadingLevel == 1)
            {
                var wrapper = new Border
                {
                    Classes = { "md-h1-wrap" },
                    Child = text,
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

        private Control BuildList(List<List<MarkdownInline>> items, bool ordered, int start)
        {
            var panel = new StackPanel { Spacing = 4 };
            if (items == null)
            {
                return panel;
            }

            for (int i = 0; i < items.Count; i++)
            {
                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                };
                var marker = new TextBlock
                {
                    Classes = { "md-list-marker" },
                    Text = ordered ? (start + i) + "." : "•",
                };
                SelectableTextBlock content = BuildRichText(items[i], "md-list-text");
                SetColumn(marker, 0);
                SetColumn(content, 1);
                row.Children.Add(marker);
                row.Children.Add(content);
                panel.Children.Add(row);
            }

            return panel;
        }

        private Control BuildBlockquote(List<MarkdownInline> inlines)
        {
            return new Border
            {
                Classes = { "md-quote" },
                Child = BuildRichText(inlines, "md-quote-text"),
            };
        }

        private Control BuildCodeBlock(string code)
        {
            var text = new SelectableTextBlock
            {
                Classes = { "md-code-text" },
                Text = code ?? string.Empty,
            };
            var scroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = text,
            };
            return new Border
            {
                Classes = { "md-code-block" },
                Child = scroll,
            };
        }

        private static Control BuildHorizontalRule()
        {
            return new Border
            {
                Classes = { "md-hr" },
            };
        }

        private Control BuildTable(List<List<List<MarkdownInline>>> rows)
        {
            if (rows == null || rows.Count == 0)
            {
                return null;
            }

            int columnCount = 0;
            for (int r = 0; r < rows.Count; r++)
            {
                if (rows[r].Count > columnCount)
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
                grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            }

            for (int r = 0; r < rows.Count; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                List<List<MarkdownInline>> rowCells = rows[r];
                for (int c = 0; c < columnCount; c++)
                {
                    List<MarkdownInline> cellInlines = c < rowCells.Count ? rowCells[c] : null;
                    var cell = new Border
                    {
                        Classes = { r == 0 ? "md-th" : "md-td" },
                        Child = BuildRichText(cellInlines, r == 0 ? "md-th-text" : "md-td-text"),
                    };
                    if (r == rows.Count - 1)
                    {
                        cell.Classes.Add("last");
                    }

                    if (c > 0)
                    {
                        cell.Classes.Add("div");
                    }

                    SetRow(cell, r);
                    SetColumn(cell, c);
                    grid.Children.Add(cell);
                }
            }

            return new Border
            {
                Classes = { "md-table" },
                Child = grid,
            };
        }

        private SelectableTextBlock BuildRichText(List<MarkdownInline> inlines, string styleClass)
        {
            var textBlock = new SelectableTextBlock
            {
                Classes = { styleClass },
                TextWrapping = TextWrapping.Wrap,
            };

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
                        var boldRun = new Run(inline.Text) { FontWeight = FontWeight.SemiBold };
                        boldRun.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("Brush.TextPrimary"));
                        textBlock.Inlines.Add(boldRun);
                        break;
                    case MarkdownInlineKind.Italic:
                        textBlock.Inlines.Add(new Run(inline.Text) { FontStyle = FontStyle.Italic });
                        break;
                    case MarkdownInlineKind.BoldItalic:
                        var boldItalicRun = new Run(inline.Text)
                        {
                            FontWeight = FontWeight.SemiBold,
                            FontStyle = FontStyle.Italic,
                        };
                        boldItalicRun.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("Brush.TextPrimary"));
                        textBlock.Inlines.Add(boldItalicRun);
                        break;
                    case MarkdownInlineKind.Strikethrough:
                        var strike = new Span { TextDecorations = TextDecorations.Strikethrough };
                        strike.Inlines.Add(new Run(inline.Text));
                        textBlock.Inlines.Add(strike);
                        break;
                    case MarkdownInlineKind.Code:
                        var codeChip = new Border
                        {
                            Classes = { "md-inline-code" },
                            Child = new TextBlock
                            {
                                Classes = { "md-inline-code-text" },
                                Text = inline.Text,
                            },
                        };
                        textBlock.Inlines.Add(new InlineUIContainer { Child = codeChip, BaselineAlignment = BaselineAlignment.Center });
                        break;
                    case MarkdownInlineKind.Link:
                        string url = inline.Url;
                        var linkButton = new Button
                        {
                            Classes = { "md-link" },
                            Content = inline.Text,
                            Cursor = new Cursor(StandardCursorType.Hand),
                        };
                        ToolTip.SetTip(linkButton, url);
                        linkButton.Click += (sender, args) =>
                        {
                            ICommand cmd = LinkCommand;
                            if (cmd != null && cmd.CanExecute(url))
                            {
                                cmd.Execute(url);
                            }
                        };
                        textBlock.Inlines.Add(new InlineUIContainer { Child = linkButton, BaselineAlignment = BaselineAlignment.Baseline });
                        break;
                    default:
                        textBlock.Inlines.Add(new Run(inline.Text));
                        break;
                }
            }

            return textBlock;
        }

        private sealed class CollapsibleContentPanel : Panel
        {
            private bool _isExpanded;
            private double _collapsedHeight = 220;
            private bool _isOverflowing;
            private bool _hasNotified;
            private double _naturalHeight;

            public event Action<bool> OverflowChanged;

            public bool IsOverflowing
            {
                get { return _isOverflowing; }
            }

            public void ResetOverflow()
            {
                _isOverflowing = false;
                _hasNotified = false;
                _naturalHeight = 0;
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

            protected override Size MeasureOverride(Size availableSize)
            {
                if (Children.Count == 0)
                {
                    UpdateOverflow(false);
                    _naturalHeight = 0;
                    return default(Size);
                }

                Control child = Children[0];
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
                var handler = OverflowChanged;
                if (handler != null)
                {
                    handler(overflowing);
                }
            }
        }
    }
}
