using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace PipingAgent.UI
{
    public sealed class BuildStudioView : UserControl
    {
        private readonly Border _tabActiveBorder;
        private readonly TextBlock _tabActiveText;
        private readonly Border _tabBatchBorder;
        private readonly TextBlock _tabBatchText;
        private readonly FrameworkElement _activePanel;
        private readonly FrameworkElement _batchPanel;
        private readonly Border _segmentContainer;
        private readonly Grid _bodyContainer;
        private readonly Border _resultCard;
        private readonly TextBlock _resultTitle;
        private readonly TextBlock _resultSubtitle;
        private readonly Button _btnBuild;
        private readonly Border _logConsoleBorder;
        private readonly TextBox _txtLog;
        private readonly Button _btnToggleLog;

        public BuildStudioView(BuildStudioViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            DataContext = model;
            Background = UiTheme.BgSurfaceBrush;
            FontFamily = UiTheme.BodyFont;

            var root = new Grid { ClipToBounds = true };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 1: Body
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Footer

            // =========================================================================
            // 1. HEADER & COMPACT MODE TABS (Tab bar placed below wrapped subtitle)
            // =========================================================================
            var headerOuter = new Border
            {
                Background = Brushes.White,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 14, 20, 12)
            };
            var header = new StackPanel();

            var titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconBadge = new Border
            {
                Width = 36,
                Height = 36,
                Background = UiTheme.PrimaryCobaltBrush,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBadge.Child = new TextBlock
            {
                Text = "3D",
                FontFamily = UiTheme.DisplayFont,
                FontWeight = FontWeights.Bold,
                FontSize = 13,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(iconBadge, 0);
            titleRow.Children.Add(iconBadge);

            var titleTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleTexts.Children.Add(new TextBlock
            {
                Text = UiText.T("Nạp bản vẽ Iso & Dựng mô hình 3D", "Load Isometric Drawings & Build 3D Model"),
                FontFamily = UiTheme.DisplayFont,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.OnSurfaceBrush
            });
            titleTexts.Children.Add(new TextBlock
            {
                Text = UiText.T(
                    "Thêm bản vẽ isometric (PDF, DWG, DXF) để phân tích MATLIST/BOM, cao độ và dựng tuyến ống AutoCAD 3D.",
                    "Add isometric drawings (PDF, DWG, DXF) to analyze MATLIST/BOM, elevations and build AutoCAD 3D piping."),
                FontSize = 11.5,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(titleTexts, 1);
            titleRow.Children.Add(titleTexts);
            header.Children.Add(titleRow);

            _segmentContainer = new Border
            {
                Background = UiTheme.SurfaceContainerBrush,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 10, 0, 0)
            };
            var segmentStack = new StackPanel { Orientation = Orientation.Horizontal };

            _tabActiveBorder = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 5, 12, 5),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            _tabActiveText = new TextBlock { Text = UiText.T("📐 Bản vẽ hiện tại", "📐 Active Drawing"), FontSize = 11.5 };
            _tabActiveBorder.Child = _tabActiveText;
            _tabActiveBorder.MouseLeftButtonDown += (_, __) =>
            {
                if (!Model.IsBuilding)
                {
                    Model.IsActiveDrawingMode = true;
                    UpdateTabVisuals();
                }
            };
            segmentStack.Children.Add(_tabActiveBorder);

            _tabBatchBorder = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(3, 0, 0, 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            _tabBatchText = new TextBlock { FontSize = 11.5 };
            _tabBatchText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BuildStudioViewModel.FileCountBadge))
            {
                StringFormat = UiText.T("📁 Nạp tệp nguồn{0}", "📁 Batch Files{0}")
            });
            _tabBatchBorder.Child = _tabBatchText;
            _tabBatchBorder.MouseLeftButtonDown += (_, __) =>
            {
                if (!Model.IsBuilding)
                {
                    Model.IsBatchMode = true;
                    UpdateTabVisuals();
                }
            };
            segmentStack.Children.Add(_tabBatchBorder);
            _segmentContainer.Child = segmentStack;
            header.Children.Add(_segmentContainer);

            headerOuter.Child = header;
            Grid.SetRow(headerOuter, 0);
            root.Children.Add(headerOuter);

            // =========================================================================
            // 2. FOOTER (RESULT + LOG TOGGLE BUTTON ABOVE PROGRESS BAR + ACTIONS)
            // =========================================================================
            var footerBorder = new Border
            {
                Background = UiTheme.SurfaceLowBrush,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(20, 10, 20, 12)
            };
            var footer = new StackPanel();

            // 2.1. RESULT CARD (Active Drawing mode only)
            _resultCard = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };

            var resultDock = new DockPanel();
            var resultBtnStack = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(resultBtnStack, Dock.Right);

            var btnView3D = new Button
            {
                Content = UiText.T("🔍 Xem mô hình 3D (AutoCAD)", "🔍 View 3D Model (AutoCAD)"),
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                FontWeight = FontWeights.SemiBold,
                FontSize = 11.5,
                Style = UiTheme.CreateRoundedButtonStyle(UiTheme.PrimaryCobaltBrush, UiTheme.PrimaryHoverBrush, Brushes.White, null, new Thickness(0)),
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(0, 0, 8, 0)
            };
            btnView3D.Click += (_, __) => View3DRequested?.Invoke(this, EventArgs.Empty);
            resultBtnStack.Children.Add(btnView3D);

            var btnOpenFolder = new Button
            {
                Content = UiText.T("📂 Mở thư mục", "📂 Open Folder"),
                Height = 30,
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 11.5,
                Style = UiTheme.CreateRoundedButtonStyle(Brushes.White, UiTheme.SurfaceContainerBrush, UiTheme.OnSurfaceVariantBrush, UiTheme.OutlineVariantBrush, new Thickness(1)),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnOpenFolder.Click += (_, __) => Model.OpenFolder();
            resultBtnStack.Children.Add(btnOpenFolder);
            resultDock.Children.Add(resultBtnStack);

            var resultTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _resultTitle = new TextBlock { FontFamily = UiTheme.DisplayFont, FontWeight = FontWeights.Bold, FontSize = 12.5 };
            _resultSubtitle = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
            resultTextStack.Children.Add(_resultTitle);
            resultTextStack.Children.Add(_resultSubtitle);
            resultDock.Children.Add(resultTextStack);

            _resultCard.Child = resultDock;
            footer.Children.Add(_resultCard);

            // 2.2. LOG BUTTON ROW ABOVE PROGRESS BAR
            var progressHeaderRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };

            _btnToggleLog = new Button
            {
                Content = UiText.T("📋 Xem nhật ký (Log)", "📋 View Log"),
                Height = 24,
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Style = UiTheme.CreateRoundedButtonStyle(Brushes.White, UiTheme.SurfaceContainerBrush, UiTheme.OnSurfaceVariantBrush, UiTheme.OutlineVariantBrush, new Thickness(1)),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            DockPanel.SetDock(_btnToggleLog, Dock.Right);
            progressHeaderRow.Children.Add(_btnToggleLog);

            var progressText = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            progressText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BuildStudioViewModel.ProgressText)));
            progressHeaderRow.Children.Add(progressText);
            footer.Children.Add(progressHeaderRow);

            // 2.3. PROGRESS BAR
            var progress = new ProgressBar
            {
                Height = 6,
                Minimum = 0,
                Maximum = 1,
                Foreground = UiTheme.PrimaryCobaltBrush,
                Background = UiTheme.SurfaceHighBrush,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 8)
            };
            progress.SetBinding(ProgressBar.ValueProperty, new Binding(nameof(BuildStudioViewModel.ProgressValue)));
            footer.Children.Add(progress);

            // 2.4. COLLAPSIBLE LIVE LOG PANEL
            _logConsoleBorder = new Border
            {
                Background = UiTheme.OnSurfaceBrush,
                BorderBrush = UiTheme.OutlineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(10, 6, 10, 6),
                Visibility = Visibility.Collapsed
            };

            var logDock = new DockPanel();
            var logBar = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            DockPanel.SetDock(logBar, Dock.Top);

            var logActions = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(logActions, Dock.Right);

            var btnCopyLog = new Button
            {
                Content = UiText.T("📋 Sao chép", "📋 Copy"),
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(0, 0, 8, 0)
            };
            btnCopyLog.Click += (_, __) =>
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(Model.LogSummary))
                    {
                        Clipboard.SetText(Model.LogSummary);
                        btnCopyLog.Content = UiText.T("✓ Đã sao chép", "✓ Copied");
                    }
                }
                catch { }
            };
            logActions.Children.Add(btnCopyLog);

            var btnClearLog = new Button
            {
                Content = UiText.T("🗑 Xóa", "🗑 Clear"),
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnClearLog.Click += (_, __) => Model.LogSummary = string.Empty;
            logActions.Children.Add(btnClearLog);
            logBar.Children.Add(logActions);

            logBar.Children.Add(new TextBlock
            {
                Text = UiText.T("NHẬT KÝ XỬ LÝ (LIVE CONSOLE)", "PROCESSING LOG (LIVE CONSOLE)"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184))
            });
            logDock.Children.Add(logBar);

            _txtLog = new TextBox
            {
                IsReadOnly = true,
                Background = Brushes.Transparent,
                Foreground = UiTheme.FreezeBrush(125, 211, 252),
                BorderThickness = new Thickness(0),
                FontFamily = UiTheme.MonoFont,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Height = 90
            };
            _txtLog.SetBinding(TextBox.TextProperty, new Binding(nameof(BuildStudioViewModel.LogSummary)));
            _txtLog.TextChanged += (_, __) => _txtLog.ScrollToEnd();
            logDock.Children.Add(_txtLog);
            _logConsoleBorder.Child = logDock;
            footer.Children.Add(_logConsoleBorder);

            _btnToggleLog.Click += (_, __) => ToggleLogPanel();

            // 2.5. ACTION ROW
            var actionRow = new DockPanel();

            _btnBuild = new Button
            {
                Content = UiText.T("⊞ Dựng mô hình 3D", "⊞ Build 3D Model"),
                Height = 36,
                MinWidth = 165,
                Padding = new Thickness(16, 0, 16, 0),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Style = UiTheme.CreateRoundedButtonStyle(UiTheme.PrimaryCobaltBrush, UiTheme.PrimaryHoverBrush, Brushes.White, null, new Thickness(0)),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            _btnBuild.Click += async (_, __) =>
            {
                if (Model.IsBatchMode && Model.Files.Count == 0)
                {
                    MessageBox.Show(
                        UiText.T("Vui lòng thêm ít nhất một tệp bản vẽ (.pdf, .dwg, .dxf) trước khi dựng mô hình 3D.", "Please add at least one drawing (.pdf, .dwg, .dxf) before building 3D."),
                        UiText.T("Nạp bản vẽ Iso & Dựng mô hình 3D", "Load Isometric Drawings & Build 3D Model"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }
                await Model.StartBuildAsync();
            };
            _btnBuild.SetBinding(Button.IsEnabledProperty, new Binding(nameof(BuildStudioViewModel.CanBuild)));
            DockPanel.SetDock(_btnBuild, Dock.Right);
            actionRow.Children.Add(_btnBuild);

            var btnClose = new Button
            {
                Content = UiText.T("Hủy", "Cancel"),
                Height = 36,
                MinWidth = 82,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Style = UiTheme.CreateRoundedButtonStyle(Brushes.White, UiTheme.SurfaceContainerBrush, UiTheme.OnSurfaceVariantBrush, UiTheme.OutlineVariantBrush, new Thickness(1)),
                Margin = new Thickness(0, 0, 10, 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnClose.Click += (_, __) => CloseRequested?.Invoke(this, EventArgs.Empty);
            DockPanel.SetDock(btnClose, Dock.Right);
            actionRow.Children.Add(btnClose);

            var estimateText = new TextBlock
            {
                FontSize = 12,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            estimateText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BuildStudioViewModel.EstimatedDurationText)));
            estimateText.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(BuildStudioViewModel.IsBatchMode))
            {
                Converter = new BoolToVisibilityConverter()
            });
            actionRow.Children.Add(estimateText);

            footer.Children.Add(actionRow);
            footerBorder.Child = footer;
            Grid.SetRow(footerBorder, 2);
            root.Children.Add(footerBorder);

            // =========================================================================
            // 3. BODY CONTAINER
            // =========================================================================
            _bodyContainer = new Grid { Margin = new Thickness(20, 14, 20, 14), ClipToBounds = true };

            _activePanel = BuildActivePanel();
            _activePanel.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(BuildStudioViewModel.IsActiveDrawingMode))
            {
                Converter = new BoolToVisibilityConverter()
            });
            _bodyContainer.Children.Add(_activePanel);

            _batchPanel = BuildBatchPanel();
            _batchPanel.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(BuildStudioViewModel.IsBatchMode))
            {
                Converter = new BoolToVisibilityConverter()
            });
            _bodyContainer.Children.Add(_batchPanel);

            Grid.SetRow(_bodyContainer, 1);
            root.Children.Add(_bodyContainer);

            Content = root;
            UpdateTabVisuals();
            UpdateResultCard();

            Model.PropertyChanged += (_, e) =>
            {
                void Update()
                {
                    if (e.PropertyName == nameof(BuildStudioViewModel.IsBuilding))
                    {
                        _btnBuild.Content = Model.IsBuilding
                            ? UiText.T("⏳ Đang dựng 3D...", "⏳ Building 3D...")
                            : (Model.IsBuildFinished
                                ? UiText.T("⊞ Dựng lại mô hình 3D", "⊞ Rebuild 3D Model")
                                : UiText.T("⊞ Dựng mô hình 3D", "⊞ Build 3D Model"));
                        _segmentContainer.IsEnabled = !Model.IsBuilding;
                        _bodyContainer.IsEnabled = !Model.IsBuilding;
                    }
                    else if (e.PropertyName == nameof(BuildStudioViewModel.IsBuildFinished)
                        || e.PropertyName == nameof(BuildStudioViewModel.CanViewSelectedResult)
                        || e.PropertyName == nameof(BuildStudioViewModel.IsActiveDrawingMode)
                        || e.PropertyName == nameof(BuildStudioViewModel.IsBatchMode))
                    {
                        UpdateResultCard();
                    }
                }

                if (Dispatcher.CheckAccess())
                {
                    Update();
                }
                else
                {
                    Dispatcher.BeginInvoke((Action)Update);
                }
            };
        }

        private void ToggleLogPanel() => SetLogVisible(_logConsoleBorder.Visibility != Visibility.Visible);

        private void SetLogVisible(bool visible)
        {
            _logConsoleBorder.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            _btnToggleLog.Content = visible
                ? UiText.T("▼ Ẩn nhật ký (Log)", "▼ Hide Log")
                : UiText.T("📋 Xem nhật ký (Log)", "📋 View Log");
        }

        public BuildStudioViewModel Model { get; }

        public event EventHandler? CloseRequested;

        public event EventHandler? View3DRequested;

        private void UpdateResultCard()
        {
            if (Model.CanViewSelectedResult)
            {
                _resultCard.Visibility = Visibility.Visible;
                if (Model.IsActiveDrawingMode && !Model.BuildSucceeded)
                {
                    _resultCard.Background = UiTheme.FreezeBrush(255, 232, 232);
                    _resultCard.BorderBrush = UiTheme.FreezeBrush(245, 194, 194);
                    _resultCard.BorderThickness = new Thickness(1);
                    _resultTitle.Foreground = UiTheme.ErrorBrush;
                    _resultSubtitle.Foreground = UiTheme.ErrorBrush;
                }
                else
                {
                    _resultCard.Background = UiTheme.FreezeBrush(234, 247, 239);
                    _resultCard.BorderBrush = UiTheme.FreezeBrush(165, 214, 183);
                    _resultCard.BorderThickness = new Thickness(1);
                    _resultTitle.Foreground = UiTheme.SuccessBrush;
                    _resultSubtitle.Foreground = UiTheme.FreezeBrush(18, 88, 44);
                }
                _resultTitle.Text = Model.BuildSucceeded
                    ? UiText.T("✓ Hoàn tất dựng mô hình 3D!", "✓ 3D Model Build Completed!")
                    : UiText.T("✕ Quá trình dựng có lỗi", "✕ Build Finished With Errors");
                _resultSubtitle.Text = Model.ResultMessage;
            }
            else
            {
                _resultCard.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateTabVisuals()
        {
            if (Model.IsActiveDrawingMode)
            {
                _tabActiveBorder.Background = Brushes.White;
                _tabActiveBorder.BorderBrush = UiTheme.OutlineVariantBrush;
                _tabActiveBorder.BorderThickness = new Thickness(1);
                _tabActiveBorder.Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.08, Color = Colors.Black };
                _tabActiveText.Foreground = UiTheme.PrimaryCobaltBrush;
                _tabActiveText.FontWeight = FontWeights.SemiBold;

                _tabBatchBorder.Background = Brushes.Transparent;
                _tabBatchBorder.BorderThickness = new Thickness(0);
                _tabBatchBorder.Effect = null;
                _tabBatchText.Foreground = UiTheme.OnSurfaceVariantBrush;
                _tabBatchText.FontWeight = FontWeights.Normal;
            }
            else
            {
                _tabBatchBorder.Background = Brushes.White;
                _tabBatchBorder.BorderBrush = UiTheme.OutlineVariantBrush;
                _tabBatchBorder.BorderThickness = new Thickness(1);
                _tabBatchBorder.Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.08, Color = Colors.Black };
                _tabBatchText.Foreground = UiTheme.PrimaryCobaltBrush;
                _tabBatchText.FontWeight = FontWeights.SemiBold;

                _tabActiveBorder.Background = Brushes.Transparent;
                _tabActiveBorder.BorderThickness = new Thickness(0);
                _tabActiveBorder.Effect = null;
                _tabActiveText.Foreground = UiTheme.OnSurfaceVariantBrush;
                _tabActiveText.FontWeight = FontWeights.Normal;
            }
        }

        private FrameworkElement BuildActivePanel()
        {
            var border = new Border
            {
                Background = Brushes.White,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(20),
                Margin = new Thickness(0, 4, 0, 4)
            };

            var sp = new StackPanel();

            var dwgHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var dwgTitle = new TextBlock
            {
                Text = $"{UiText.T("Bản vẽ hiện tại", "Active Drawing")}: {Model.Host.ActiveDrawingName}",
                FontWeight = FontWeights.Bold,
                FontSize = 14,
                Foreground = UiTheme.OnSurfaceBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            dwgHeader.Children.Add(dwgTitle);
            sp.Children.Add(dwgHeader);

            var statusAlert = new Border
            {
                Background = Model.Host.HasActiveModel
                    ? new SolidColorBrush(Color.FromRgb(236, 253, 245))
                    : new SolidColorBrush(Color.FromRgb(239, 246, 255)),
                BorderBrush = Model.Host.HasActiveModel
                    ? new SolidColorBrush(Color.FromRgb(167, 243, 208))
                    : new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 16)
            };

            var alertText = new TextBlock
            {
                Text = Model.Host.HasActiveModel
                    ? UiText.T("✓ Đã có dữ liệu nhận diện mô hình tuyến ống sẵn sàng dựng 3D.", "✓ Recognized piping model data is ready to build 3D.")
                    : UiText.T("ℹ Chưa có dữ liệu quét trước. Khi bấm Dựng, lệnh sẽ tự động quét ModelSpace của CAD.", "ℹ No pre-scan data found. Clicking Build will automatically scan CAD ModelSpace."),
                Foreground = Model.Host.HasActiveModel
                    ? new SolidColorBrush(Color.FromRgb(6, 95, 70))
                    : new SolidColorBrush(Color.FromRgb(30, 64, 175)),
                FontSize = 12
            };
            statusAlert.Child = alertText;
            sp.Children.Add(statusAlert);

            var optGroup = new Border
            {
                Background = UiTheme.SurfaceLowBrush,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var optStack = new StackPanel();

            var optTitle = new TextBlock
            {
                Text = UiText.T("VỊ TRÍ DỰNG MÔ HÌNH 3D", "3D MODEL TARGET LOCATION"),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                Margin = new Thickness(0, 0, 0, 10)
            };
            optStack.Children.Add(optTitle);

            var rbCurrent = new RadioButton
            {
                Content = UiText.T("Dựng trực tiếp vào bản vẽ hiện tại (Hientai)", "Build directly into Active Drawing"),
                FontWeight = FontWeights.SemiBold,
                IsChecked = true,
                Margin = new Thickness(0, 0, 0, 2)
            };
            optStack.Children.Add(rbCurrent);

            var rbCurrentSub = new TextBlock
            {
                Text = UiText.T(
                    "Tạo các khối 3D Solid trực tiếp lên ModelSpace trên layer riêng (PA-<tuyến>), hoàn tác sạch sẽ chỉ bằng 1 lệnh Undo.",
                    "Creates 3D Solids directly in ModelSpace on dedicated layers (PA-<line>), cleanly reversible with a single Undo."),
                FontSize = 11,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                Margin = new Thickness(20, 0, 0, 12)
            };
            optStack.Children.Add(rbCurrentSub);

            var rbNew = new RadioButton
            {
                Content = UiText.T("Dựng vào bản vẽ DWG 3D mới (Moi)", "Build into a new 3D DWG drawing"),
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 2)
            };
            rbNew.Checked += (_, __) => Model.ActiveBuildIntoNewDrawing = true;
            rbCurrent.Checked += (_, __) => Model.ActiveBuildIntoNewDrawing = false;
            optStack.Children.Add(rbNew);

            var rbNewSub = new TextBlock
            {
                Text = UiText.T(
                    "Tạo tệp <tên>-3D.dwg độc lập, giữ nguyên bản vẽ 2D hiện tại làm nền tham chiếu (Xref).",
                    "Creates a standalone <name>-3D.dwg while keeping the current 2D drawing as Xref underlay."),
                FontSize = 11,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                Margin = new Thickness(20, 0, 0, 4)
            };
            optStack.Children.Add(rbNewSub);

            optGroup.Child = optStack;
            sp.Children.Add(optGroup);

            // SCANNED COMPONENT INVENTORY
            var invHeader = new DockPanel { Margin = new Thickness(0, 10, 0, 6) };

            var invBadge = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(240, 253, 244)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(187, 247, 208)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var invBadgeText = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52))
            };
            invBadgeText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BuildStudioViewModel.ComponentsBadge)));
            invBadge.Child = invBadgeText;
            invHeader.Children.Add(invBadge);

            var invTitle = new TextBlock
            {
                Text = UiText.T("DANH SÁCH CẤU KIỆN QUÉT ĐƯỢC (SCANNED COMPONENT INVENTORY)", "SCANNED COMPONENT INVENTORY"),
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            invHeader.Children.Add(invTitle);

            var invHint = new TextBlock
            {
                Text = UiText.T("💡 Click đúp ô Tag, DN, OD, Dài/R để sửa trước khi Dựng", "💡 Double-click Tag, DN, OD or Length/R to edit before build"),
                FontSize = 11,
                Foreground = UiTheme.OutlineBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            invHeader.Children.Add(invHint);
            sp.Children.Add(invHeader);

            var dg = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HorizontalGridLinesBrush = UiTheme.SurfaceContainerBrush,
                Background = Brushes.White,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(1),
                RowHeight = 26,
                FontSize = 11,
                Foreground = UiTheme.OnSurfaceBrush,
                Height = 240,
                Margin = new Thickness(0, 0, 0, 4)
            };
            dg.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(BuildStudioViewModel.Components)));

            dg.Columns.Add(new DataGridTextColumn { Header = UiText.T("STT", "#"), Binding = new Binding(nameof(ScannedComponentItem.Index)), IsReadOnly = true, Width = 38 });
            dg.Columns.Add(new DataGridTextColumn { Header = "ID", Binding = new Binding(nameof(ScannedComponentItem.Id)), IsReadOnly = true, Width = 70 });
            dg.Columns.Add(new DataGridTextColumn { Header = UiText.T("Loại", "Type"), Binding = new Binding(nameof(ScannedComponentItem.Type)), IsReadOnly = true, Width = 115 });
            dg.Columns.Add(new DataGridTextColumn { Header = UiText.T("Ký hiệu / Tag", "Tag"), Binding = new Binding(nameof(ScannedComponentItem.Tag)), Width = 140 });
            dg.Columns.Add(new DataGridTextColumn { Header = "DN", Binding = new Binding(nameof(ScannedComponentItem.Dn)), Width = 48 });
            dg.Columns.Add(new DataGridTextColumn { Header = "OD (mm)", Binding = new Binding(nameof(ScannedComponentItem.Od)), Width = 62 });
            dg.Columns.Add(new DataGridTextColumn { Header = UiText.T("Dài / R (mm)", "Length / R (mm)"), Binding = new Binding(nameof(ScannedComponentItem.Length)), Width = 85 });
            dg.Columns.Add(new DataGridTextColumn { Header = UiText.T("Tọa độ tâm (X,Y,Z)", "Center (X,Y,Z)"), Binding = new Binding(nameof(ScannedComponentItem.Position)), IsReadOnly = true, Width = 130 });
            dg.Columns.Add(new DataGridTextColumn { Header = UiText.T("Cổng & Kết nối", "Ports & Connections"), Binding = new Binding(nameof(ScannedComponentItem.PortsSummary)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

            dg.CellEditEnding += (_, e) =>
            {
                if (e.Row.Item is ScannedComponentItem item)
                {
                    Model.UpdateComponent(item);
                }
            };

            sp.Children.Add(dg);

            border.Child = sp;
            return border;
        }

        private FrameworkElement BuildBatchPanel()
        {
            var panelGrid = new Grid { ClipToBounds = true };
            panelGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Dropzone
            panelGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 130 }); // 1: File cards list
            panelGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Spec & Mode dropdowns + Checkboxes + Advanced toggle

            // 1. DROPZONE
            var dropzone = new Grid
            {
                Margin = new Thickness(0, 0, 0, 12),
                AllowDrop = true,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            dropzone.Children.Add(new Border
            {
                Background = UiTheme.SurfaceLowBrush,
                CornerRadius = new CornerRadius(8)
            });
            dropzone.Children.Add(new Rectangle
            {
                Stroke = UiTheme.OutlineVariantBrush,
                StrokeThickness = 1.4,
                StrokeDashArray = new DoubleCollection { 5, 4 },
                RadiusX = 8,
                RadiusY = 8,
                IsHitTestVisible = false
            });

            var dropStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 16, 16, 16)
            };

            var cloudCircle = new Border
            {
                Width = 42,
                Height = 42,
                CornerRadius = new CornerRadius(21),
                Background = UiTheme.FreezeBrush(220, 233, 248),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            };
            cloudCircle.Child = new TextBlock
            {
                Text = "☁",
                FontSize = 18,
                Foreground = UiTheme.PrimaryCobaltBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dropStack.Children.Add(cloudCircle);

            dropStack.Children.Add(new TextBlock
            {
                Text = UiText.T("Kéo thả bản vẽ Iso vào đây hoặc chọn từ máy tính", "Drag & drop Isometric drawings here or browse files"),
                FontFamily = UiTheme.DisplayFont,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.OnSurfaceBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            dropStack.Children.Add(new TextBlock
            {
                Text = UiText.T("Hỗ trợ tệp .PDF (vector hoặc bản scan), .DWG và .DXF (tối đa 50 MB/tệp)", "Supports .PDF (vector or scanned), .DWG and .DXF (up to 50 MB/file)"),
                FontSize = 11.5,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 10)
            });

            var btnChooseFiles = new Button
            {
                Content = UiText.T("+ Chọn tệp PDF / DWG", "+ Choose PDF / DWG Files"),
                Height = 32,
                Padding = new Thickness(14, 0, 14, 0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Style = UiTheme.CreateRoundedButtonStyle(Brushes.White, UiTheme.SurfaceContainerBrush, UiTheme.OnSurfaceBrush, UiTheme.OutlineVariantBrush, new Thickness(1)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnChooseFiles.Click += (_, __) => Model.BrowseFiles();
            dropStack.Children.Add(btnChooseFiles);
            dropzone.Children.Add(dropStack);

            void HandleFileDrop(object _, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                    Model.AddFiles(files);
                }
            }
            dropzone.Drop += HandleFileDrop;

            Grid.SetRow(dropzone, 0);
            panelGrid.Children.Add(dropzone);

            // 2. FILE CARDS LIST + HEADER
            var listSection = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            listSection.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listSection.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var listHeaderDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var lblScanStatus = new TextBlock
            {
                FontSize = 11.5,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            lblScanStatus.SetBinding(TextBlock.TextProperty, new Binding(nameof(BuildStudioViewModel.QuickScanStatusText)));
            DockPanel.SetDock(lblScanStatus, Dock.Right);
            listHeaderDock.Children.Add(lblScanStatus);

            var lblFileHeader = new TextBlock
            {
                FontFamily = UiTheme.DisplayFont,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.OnSurfaceBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            lblFileHeader.SetBinding(TextBlock.TextProperty, new Binding(nameof(BuildStudioViewModel.FileListHeaderText)));
            listHeaderDock.Children.Add(lblFileHeader);

            Grid.SetRow(listHeaderDock, 0);
            listSection.Children.Add(listHeaderDock);

            var fileListBox = new ListBox
            {
                ItemsSource = Model.Files,
                AllowDrop = true,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0),
                ItemContainerStyle = UiTheme.CreateFileItemContainerStyle(),
                ToolTip = UiText.T(
                    "Chuột trái vào thẻ đã Hoàn tất để xem mô hình 3D hoặc mở thư mục (nhấp đúp để mở ngay)",
                    "Left-click a Completed card to show 3D model or open folder actions (double-click to open)")
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(fileListBox, ScrollBarVisibility.Disabled);
            fileListBox.SetBinding(ListBox.SelectedItemProperty, new Binding(nameof(BuildStudioViewModel.SelectedItem)) { Mode = BindingMode.TwoWay });
            fileListBox.ItemTemplate = BuildFileCardTemplate();
            fileListBox.Drop += HandleFileDrop;
            fileListBox.MouseDoubleClick += (_, __) => Model.OpenResultDrawing();

            Grid.SetRow(fileListBox, 1);
            listSection.Children.Add(fileListBox);

            Grid.SetRow(listSection, 1);
            panelGrid.Children.Add(listSection);

            // 3. SPEC, ASSEMBLY MODE, 2 CHECKBOXES & COLLAPSIBLE ADVANCED OPTIONS
            var optionsStack = new StackPanel();

            var comboGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            comboGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            comboGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            comboGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var comboStyle = UiTheme.CreateRoundedComboBoxStyle();

            var leftSpecStack = new StackPanel();
            leftSpecStack.Children.Add(new TextBlock
            {
                Text = UiText.T("Pipe Spec mục tiêu (AutoCAD 3D)", "Target Pipe Spec (AutoCAD 3D)"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            leftSpecStack.Children.Add(UiTheme.BuildRoundedCombo(
                comboStyle,
                Model.PipeSpecOptions,
                nameof(PipeSpecOption.Code),
                nameof(PipeSpecOption.DisplayName),
                Model,
                nameof(BuildStudioViewModel.PipeStandard)));
            Grid.SetColumn(leftSpecStack, 0);
            comboGrid.Children.Add(leftSpecStack);

            var rightModeStack = new StackPanel();
            rightModeStack.Children.Add(new TextBlock
            {
                Text = UiText.T("Chế độ dựng tuyến 3D", "3D Assembly Mode"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            rightModeStack.Children.Add(UiTheme.BuildRoundedCombo(
                comboStyle,
                Model.AssemblyModeOptions,
                nameof(AssemblyModeOption.Mode),
                nameof(AssemblyModeOption.DisplayName),
                Model,
                nameof(BuildStudioViewModel.AssemblyMode)));
            Grid.SetColumn(rightModeStack, 2);
            comboGrid.Children.Add(rightModeStack);

            optionsStack.Children.Add(comboGrid);

            var chkReadBom = new CheckBox
            {
                Content = UiText.T(
                    "Tự động đọc bảng Bill of Materials (MATLIST) & Cut Piece List để ánh xạ phụ kiện (Valve, Filter, Reducing Union)",
                    "Automatically read Bill of Materials (MATLIST) & Cut Piece List to map fittings (Valve, Filter, Reducing Union)"),
                FontSize = 12,
                Foreground = UiTheme.OnSurfaceBrush,
                Margin = new Thickness(0, 0, 0, 6)
            };
            chkReadBom.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(BuildStudioViewModel.ReadBomAndCutList)) { Mode = BindingMode.TwoWay });
            optionsStack.Children.Add(chkReadBom);

            var chkMatchCont = new CheckBox
            {
                Content = UiText.T(
                    "Khớp tọa độ điểm nối tiếp (CONT'D ON / FROM) khi gom tuyến AutoCAD 3D",
                    "Match continuation coordinates (CONT'D ON / FROM) when stitching AutoCAD 3D lines"),
                FontSize = 12,
                Foreground = UiTheme.OnSurfaceBrush,
                Margin = new Thickness(0, 0, 0, 6)
            };
            chkMatchCont.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(BuildStudioViewModel.MatchContinuations)) { Mode = BindingMode.TwoWay });
            optionsStack.Children.Add(chkMatchCont);

            // Collapsible Advanced Settings
            var advToggle = new Button
            {
                Content = UiText.T("▸ Tùy chọn xuất & Nâng cao", "▸ Export & Advanced Options"),
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = UiTheme.TertiaryAmberBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(0, 2, 0, 2),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            optionsStack.Children.Add(advToggle);

            var advBorder = new Border
            {
                Background = UiTheme.SurfaceLowBrush,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed
            };
            var advGrid = new Grid();
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            advGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lblOut = new TextBlock { Text = UiText.T("Thư mục xuất:", "Output folder:"), FontSize = 11, Foreground = UiTheme.OnSurfaceVariantBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            Grid.SetColumn(lblOut, 0);
            advGrid.Children.Add(lblOut);

            var textBoxStyle = UiTheme.CreateRoundedTextBoxStyle();
            var txtOut = new TextBox
            {
                Height = 24,
                FontSize = 11,
                Style = textBoxStyle,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 0, 6, 0)
            };
            txtOut.SetBinding(TextBox.TextProperty, new Binding(nameof(BuildStudioViewModel.OutputDirectory)));
            Grid.SetColumn(txtOut, 1);
            advGrid.Children.Add(txtOut);

            var btnBrowseOut = new Button
            {
                Content = "...",
                Width = 24,
                Height = 24,
                Style = UiTheme.CreateRoundedButtonStyle(Brushes.White, UiTheme.SurfaceContainerBrush, UiTheme.OnSurfaceVariantBrush, UiTheme.OutlineVariantBrush, new Thickness(1)),
                Margin = new Thickness(4, 0, 0, 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnBrowseOut.Click += (_, __) => Model.BrowseFolder();
            Grid.SetColumn(btnBrowseOut, 2);
            advGrid.Children.Add(btnBrowseOut);

            var lblDn = new TextBlock { Text = UiText.T("DN dự phòng:", "Fallback DN:"), FontSize = 11, Foreground = UiTheme.OnSurfaceVariantBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
            Grid.SetColumn(lblDn, 3);
            advGrid.Children.Add(lblDn);

            var txtDn = new TextBox
            {
                Height = 24,
                Width = 44,
                FontFamily = UiTheme.MonoFont,
                FontSize = 11,
                Style = textBoxStyle,
                Padding = new Thickness(4, 0, 4, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            txtDn.SetBinding(TextBox.TextProperty, new Binding(nameof(BuildStudioViewModel.DefaultDn)));
            Grid.SetColumn(txtDn, 4);
            advGrid.Children.Add(txtDn);

            var chkAutoOpen = new CheckBox
            {
                Content = UiText.T("Tự động mở 3D", "Auto-open 3D"),
                FontSize = 11,
                Foreground = UiTheme.OnSurfaceBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            chkAutoOpen.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(BuildStudioViewModel.AutoOpenResult)) { Mode = BindingMode.TwoWay });
            Grid.SetColumn(chkAutoOpen, 5);
            advGrid.Children.Add(chkAutoOpen);

            var chkPorts = new CheckBox
            {
                Content = UiText.T("Hiện cổng nối", "Show Ports"),
                ToolTip = UiText.T("Hiển thị vòng tròn đánh dấu cổng kết nối trên layer PIPE_PORTS_OPEN", "Show open port markers on PIPE_PORTS_OPEN layer"),
                FontSize = 11,
                Foreground = UiTheme.OnSurfaceBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            chkPorts.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(BuildStudioViewModel.ShowPortMarkers)) { Mode = BindingMode.TwoWay });
            Grid.SetColumn(chkPorts, 6);
            advGrid.Children.Add(chkPorts);

            advBorder.Child = advGrid;
            optionsStack.Children.Add(advBorder);

            advToggle.Click += (_, __) =>
            {
                var open = advBorder.Visibility != Visibility.Visible;
                advBorder.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                advToggle.Content = open
                    ? UiText.T("▾ Tùy chọn xuất & Nâng cao", "▾ Export & Advanced Options")
                    : UiText.T("▸ Tùy chọn xuất & Nâng cao", "▸ Export & Advanced Options");
            };

            Grid.SetRow(optionsStack, 2);
            panelGrid.Children.Add(optionsStack);

            return panelGrid;
        }

        private static FrameworkElementFactory CreateInlineActionButton(
            string label,
            Style style,
            Thickness margin,
            RoutedEventHandler clickHandler)
        {
            var btn = new FrameworkElementFactory(typeof(Button));
            btn.SetValue(ContentControl.ContentProperty, label);
            btn.SetValue(FrameworkElement.HeightProperty, 26.0);
            btn.SetValue(Control.PaddingProperty, new Thickness(10, 0, 10, 0));
            btn.SetValue(Control.FontSizeProperty, 11.0);
            btn.SetValue(Control.FontWeightProperty, FontWeights.SemiBold);
            btn.SetValue(FrameworkElement.StyleProperty, style);
            btn.SetValue(FrameworkElement.MarginProperty, margin);
            btn.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            btn.SetValue(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand);
            btn.AddHandler(Button.ClickEvent, clickHandler);
            return btn;
        }

        private DataTemplate BuildFileCardTemplate()
        {
            var template = new DataTemplate(typeof(BatchFileItem));

            var grid = new FrameworkElementFactory(typeof(Grid));

            var col0 = new FrameworkElementFactory(typeof(ColumnDefinition));
            col0.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
            var col1 = new FrameworkElementFactory(typeof(ColumnDefinition));
            col1.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            var col2 = new FrameworkElementFactory(typeof(ColumnDefinition));
            col2.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
            var col3 = new FrameworkElementFactory(typeof(ColumnDefinition));
            col3.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
            var col4 = new FrameworkElementFactory(typeof(ColumnDefinition));
            col4.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
            grid.AppendChild(col0);
            grid.AppendChild(col1);
            grid.AppendChild(col2);
            grid.AppendChild(col3);
            grid.AppendChild(col4);

            // Col 0: Format Badge (4px radius)
            var fmtBadge = new FrameworkElementFactory(typeof(Border));
            fmtBadge.SetValue(Grid.ColumnProperty, 0);
            fmtBadge.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            fmtBadge.SetValue(Border.PaddingProperty, new Thickness(8, 5, 8, 5));
            fmtBadge.SetValue(Border.MarginProperty, new Thickness(0, 0, 12, 0));
            fmtBadge.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            fmtBadge.SetBinding(Border.BackgroundProperty, new Binding(nameof(BatchFileItem.FormatBadgeBackground)));

            var fmtText = new FrameworkElementFactory(typeof(TextBlock));
            fmtText.SetValue(TextBlock.FontFamilyProperty, UiTheme.MonoFont);
            fmtText.SetValue(TextBlock.FontSizeProperty, 11.0);
            fmtText.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            fmtText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BatchFileItem.Format)));
            fmtText.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(BatchFileItem.FormatBadgeForeground)));
            fmtBadge.AppendChild(fmtText);
            grid.AppendChild(fmtBadge);

            // Col 1: File Name + Size + QuickScan Summary
            var infoStack = new FrameworkElementFactory(typeof(StackPanel));
            infoStack.SetValue(Grid.ColumnProperty, 1);
            infoStack.SetValue(StackPanel.VerticalAlignmentProperty, VerticalAlignment.Center);

            var topLine = new FrameworkElementFactory(typeof(StackPanel));
            topLine.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

            var nameText = new FrameworkElementFactory(typeof(TextBlock));
            nameText.SetValue(TextBlock.FontSizeProperty, 12.5);
            nameText.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            nameText.SetValue(TextBlock.ForegroundProperty, UiTheme.OnSurfaceBrush);
            nameText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BatchFileItem.FileName)));
            topLine.AppendChild(nameText);

            var sizeText = new FrameworkElementFactory(typeof(TextBlock));
            sizeText.SetValue(TextBlock.FontFamilyProperty, UiTheme.MonoFont);
            sizeText.SetValue(TextBlock.FontSizeProperty, 11.0);
            sizeText.SetValue(TextBlock.ForegroundProperty, UiTheme.OutlineBrush);
            sizeText.SetValue(TextBlock.MarginProperty, new Thickness(8, 0, 0, 0));
            sizeText.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            sizeText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BatchFileItem.FileSizeDisplay)));
            topLine.AppendChild(sizeText);
            infoStack.AppendChild(topLine);

            var subText = new FrameworkElementFactory(typeof(TextBlock));
            subText.SetValue(TextBlock.FontSizeProperty, 11.5);
            subText.SetValue(TextBlock.ForegroundProperty, UiTheme.OnSurfaceVariantBrush);
            subText.SetValue(TextBlock.MarginProperty, new Thickness(0, 2, 0, 0));
            subText.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            subText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BatchFileItem.ScanSummary)));
            infoStack.AppendChild(subText);
            grid.AppendChild(infoStack);

            // Col 2: Status Green/Blue/Red Pill
            var statusPill = new FrameworkElementFactory(typeof(Border));
            statusPill.SetValue(Grid.ColumnProperty, 2);
            statusPill.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            statusPill.SetValue(Border.PaddingProperty, new Thickness(10, 4, 10, 4));
            statusPill.SetValue(Border.MarginProperty, new Thickness(10, 0, 8, 0));
            statusPill.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            statusPill.SetBinding(Border.BackgroundProperty, new Binding(nameof(BatchFileItem.StatusBadgeBackground)));

            var statusText = new FrameworkElementFactory(typeof(TextBlock));
            statusText.SetValue(TextBlock.FontSizeProperty, 11.0);
            statusText.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            statusText.SetBinding(TextBlock.TextProperty, new Binding(nameof(BatchFileItem.StatusDisplay)));
            statusText.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(BatchFileItem.StatusBadgeForeground)));
            statusPill.AppendChild(statusText);
            grid.AppendChild(statusPill);

            // Col 3: Inline Vertical Action List (Visible ONLY when Completed + Left-Clicked)
            var inlineActions = new FrameworkElementFactory(typeof(StackPanel));
            inlineActions.SetValue(Grid.ColumnProperty, 3);
            inlineActions.SetValue(StackPanel.OrientationProperty, Orientation.Vertical);
            inlineActions.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            inlineActions.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 0, 8, 0));
            inlineActions.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(BatchFileItem.ShowResultActions))
            {
                Converter = new BoolToVisibilityConverter()
            });

            var primaryActionStyle = UiTheme.CreateRoundedButtonStyle(UiTheme.PrimaryCobaltBrush, UiTheme.PrimaryHoverBrush, Brushes.White, null, new Thickness(0), 6);
            var secondaryActionStyle = UiTheme.CreateRoundedButtonStyle(Brushes.White, UiTheme.SurfaceContainerBrush, UiTheme.OnSurfaceVariantBrush, UiTheme.OutlineVariantBrush, new Thickness(1), 6);

            inlineActions.AppendChild(CreateInlineActionButton(
                UiText.T("🔍 Xem mô hình 3D (AutoCAD)", "🔍 View 3D Model (AutoCAD)"),
                primaryActionStyle,
                new Thickness(0, 0, 0, 4),
                (sender, _) =>
                {
                    if (sender is Button btn && btn.DataContext is BatchFileItem fileItem)
                    {
                        Model.SelectedItem = fileItem;
                        View3DRequested?.Invoke(this, EventArgs.Empty);
                    }
                }));

            inlineActions.AppendChild(CreateInlineActionButton(
                UiText.T("📂 Mở thư mục", "📂 Open Folder"),
                secondaryActionStyle,
                new Thickness(0),
                (sender, _) =>
                {
                    if (sender is Button btn && btn.DataContext is BatchFileItem fileItem)
                    {
                        Model.SelectedItem = fileItem;
                        Model.OpenFolder();
                    }
                }));
            grid.AppendChild(inlineActions);

            // Col 4: Trash Remove Button
            var btnDelete = new FrameworkElementFactory(typeof(Button));
            btnDelete.SetValue(Grid.ColumnProperty, 4);
            btnDelete.SetValue(Button.ContentProperty, "🗑");
            btnDelete.SetValue(Button.FontSizeProperty, 13.0);
            btnDelete.SetValue(Button.ForegroundProperty, UiTheme.OutlineBrush);
            btnDelete.SetValue(Button.BackgroundProperty, Brushes.Transparent);
            btnDelete.SetValue(Button.BorderThicknessProperty, new Thickness(0));
            btnDelete.SetValue(Button.PaddingProperty, new Thickness(6, 4, 6, 4));
            btnDelete.SetValue(Button.CursorProperty, System.Windows.Input.Cursors.Hand);
            btnDelete.SetValue(Button.ToolTipProperty, UiText.T("Xóa tệp khỏi danh sách", "Remove file from list"));
            btnDelete.AddHandler(Button.ClickEvent, new RoutedEventHandler((sender, _) =>
            {
                if (sender is Button btn && btn.DataContext is BatchFileItem fileItem)
                {
                    Model.RemoveFile(fileItem);
                }
            }));
            grid.AppendChild(btnDelete);

            template.VisualTree = grid;
            return template;
        }
    }
}
