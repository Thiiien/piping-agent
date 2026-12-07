using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using PipingAgent.Core.Pid;

namespace PipingAgent.UI
{
    public sealed class PidScanView : UserControl
    {
        public event EventHandler? CloseRequested;

        public PidScanView(PidScanViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            DataContext = model;
            Background = UiTheme.BgSurfaceBrush;
            FontFamily = UiTheme.BodyFont;

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Input & Options
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(145) }); // Pages list
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Results tabs
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            var header = BuildHeader();
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var toolbar = BuildInputToolbar();
            Grid.SetRow(toolbar, 1);
            root.Children.Add(toolbar);

            var pagesGrid = BuildPagesGrid();
            Grid.SetRow(pagesGrid, 2);
            root.Children.Add(pagesGrid);

            var tabs = BuildResultTabs();
            Grid.SetRow(tabs, 3);
            root.Children.Add(tabs);

            var footer = BuildFooter();
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            Content = root;
        }

        public PidScanViewModel Model { get; }

        private Border BuildHeader()
        {
            var outer = new Border
            {
                Background = Brushes.White,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 12, 18, 12),
            };
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var badge = new Border
            {
                Width = 42,
                Height = 36,
                Background = UiTheme.PrimaryCobaltBrush,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 12, 0),
                Child = new TextBlock
                {
                    Text = "P&ID",
                    FontFamily = UiTheme.DisplayFont,
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Grid.SetColumn(badge, 0);
            row.Children.Add(badge);

            var titles = new StackPanel();
            titles.Children.Add(new TextBlock
            {
                Text = UiText.T("Bóc tách MTO từ bản vẽ P&ID (AI Vision + OCR)", "P&ID MTO Extraction (AI Vision + OCR)"),
                FontFamily = UiTheme.DisplayFont,
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.OnSurfaceBrush,
            });
            titles.Children.Add(new TextBlock
            {
                Text = UiText.T(
                    "Nạp tệp PDF hoặc ảnh P&ID, tự phân loại trang Legend/Sơ đồ, bóc tách Van / Inline Component / Instrument, rà soát và xuất Excel/PDF.",
                    "Add P&ID PDFs or images, triage Legend/Diagram pages, extract Valves / Inline Components / Instruments, review and export Excel/PDF."),
                FontSize = 11.5,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                TextWrapping = TextWrapping.Wrap,
            });
            Grid.SetColumn(titles, 1);
            row.Children.Add(titles);

            outer.Child = row;
            return outer;
        }

        private Border BuildInputToolbar()
        {
            var card = new Border
            {
                Background = UiTheme.SurfaceLowBrush,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 10, 18, 10),
            };

            var stack = new StackPanel();

            var topRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var btnAdd = PrimaryButton(UiText.T("+ Thêm bản vẽ P&ID...", "+ Add P&ID Files..."));
            btnAdd.Margin = new Thickness(0, 0, 8, 4);
            btnAdd.Click += (_, __) => Model.AddFiles();
            topRow.Children.Add(btnAdd);

            var btnOpen = SecondaryButton(UiText.T("Mở phiên (.json)...", "Load Session..."));
            btnOpen.Margin = new Thickness(0, 0, 8, 4);
            btnOpen.Click += (_, __) => RunSafe(() => Model.LoadSessionFromFile());
            topRow.Children.Add(btnOpen);

            var btnClear = SecondaryButton(UiText.T("Xóa danh sách", "Clear"));
            btnClear.Margin = new Thickness(0, 0, 16, 4);
            btnClear.Click += (_, __) => Model.ClearPages();
            topRow.Children.Add(btnClear);

            var btnScan = PrimaryButton(UiText.T("Quét P&ID", "Scan P&ID"));
            btnScan.Margin = new Thickness(0, 0, 8, 4);
            btnScan.SetBinding(IsEnabledProperty, new Binding(nameof(PidScanViewModel.CanStartScan)));
            btnScan.Click += async (_, __) => await Model.StartScanAsync();
            topRow.Children.Add(btnScan);

            var btnCancel = SecondaryButton(UiText.T("Hủy", "Cancel"));
            btnCancel.Margin = new Thickness(0, 0, 8, 4);
            btnCancel.SetBinding(IsEnabledProperty, new Binding(nameof(PidScanViewModel.IsScanning)));
            btnCancel.Click += (_, __) => Model.CancelScan();
            topRow.Children.Add(btnCancel);

            stack.Children.Add(topRow);

            var optRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var rbHigh = new RadioButton
            {
                Content = UiText.T("Chính xác cao (lưới 2×2 + khử trùng)", "High Accuracy (2×2 tiles + dedup)"),
                GroupName = "ScanMode",
                Margin = new Thickness(0, 0, 14, 4),
                VerticalAlignment = VerticalAlignment.Center,
            };
            rbHigh.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(PidScanViewModel.IsHighAccuracy)) { Mode = BindingMode.TwoWay });
            optRow.Children.Add(rbHigh);

            var rbFast = new RadioButton
            {
                Content = UiText.T("Nhanh (1 ảnh toàn trang)", "Fast (full page)"),
                GroupName = "ScanMode",
                Margin = new Thickness(0, 0, 16, 4),
                VerticalAlignment = VerticalAlignment.Center,
            };
            rbFast.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(PidScanViewModel.IsHighAccuracy)) { Mode = BindingMode.OneWay, Converter = new InverseBoolConverter() });
            optRow.Children.Add(rbFast);

            var chkNorm = new CheckBox
            {
                Content = UiText.T("Chuẩn hóa PMS/Catalog", "Normalize PMS/Catalog"),
                Margin = new Thickness(0, 0, 16, 4),
                VerticalAlignment = VerticalAlignment.Center,
            };
            chkNorm.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(PidScanViewModel.NormalizeWithLibrary)) { Mode = BindingMode.TwoWay });
            optRow.Children.Add(chkNorm);

            optRow.Children.Add(new TextBlock
            {
                Text = "Vision Model:",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 4),
                Foreground = UiTheme.OnSurfaceVariantBrush,
            });
            var cbModel = new ComboBox
            {
                Width = 220,
                IsEditable = true,
                IsTextSearchEnabled = true,
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(0, 0, 12, 4),
                ToolTip = UiText.T("Chọn Vision Model hỗ trợ ảnh (tự nạp từ endpoint /v1/models) hoặc gõ tên model rồi lưu tự động.", "Pick an image-capable Vision Model (fetched from /v1/models) or type one."),
            };
            cbModel.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(PidScanViewModel.AvailableVisionModels)) { Mode = BindingMode.OneWay });
            cbModel.SetBinding(ComboBox.TextProperty, new Binding(nameof(PidScanViewModel.VisionModel)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            optRow.Children.Add(cbModel);

            optRow.Children.Add(new TextBlock
            {
                Text = UiText.T("Dự án:", "Project:"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 4),
                Foreground = UiTheme.OnSurfaceVariantBrush,
            });
            var txtProj = new TextBox { Width = 170, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0, 0, 0, 4) };
            txtProj.SetBinding(TextBox.TextProperty, new Binding(nameof(PidScanViewModel.ProjectTitle)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            optRow.Children.Add(txtProj);

            stack.Children.Add(optRow);
            card.Child = stack;
            return card;
        }

        private Border BuildPagesGrid()
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                Background = Brushes.White,
                BorderThickness = new Thickness(0),
            };
            grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(PidScanViewModel.Pages)));

            grid.Columns.Add(new DataGridCheckBoxColumn { Header = UiText.T("Quét", "Scan"), Binding = new Binding(nameof(PidPageRow.Selected)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 50 });
            grid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Tệp", "File"), Binding = new Binding(nameof(PidPageRow.FileName)) { Mode = BindingMode.OneWay }, Width = 220, IsReadOnly = true });
            grid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Trang", "Page"), Binding = new Binding(nameof(PidPageRow.PageNumber)) { Mode = BindingMode.OneWay }, Width = 55, IsReadOnly = true });
            grid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = UiText.T("Phân loại", "Category"),
                ItemsSource = Enum.GetValues(typeof(PidDocumentCategory)),
                SelectedItemBinding = new Binding(nameof(PidPageRow.Category)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                Width = 115,
            });
            grid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Khổ trang", "Size"), Binding = new Binding(nameof(PidPageRow.SizeSummary)) { Mode = BindingMode.OneWay }, Width = 110, IsReadOnly = true });
            grid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Nhận định phân loại", "Triage Notes"), Binding = new Binding(nameof(PidPageRow.SuggestedReason)) { Mode = BindingMode.OneWay }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), IsReadOnly = true });

            return new Border
            {
                Margin = new Thickness(18, 10, 18, 6),
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Child = grid,
            };
        }

        private TabControl BuildResultTabs()
        {
            var tabs = new TabControl { Margin = new Thickness(18, 4, 18, 8) };

            // Tab 1: Tổng hợp MTO
            var summaryGrid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                Background = Brushes.White,
            };
            summaryGrid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(PidScanViewModel.SummaryRows)));
            summaryGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Nhóm", "Category"), Binding = new Binding(nameof(PidSummaryRow.Category)), Width = 125 });
            summaryGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Loại đối tượng", "Component Type"), Binding = new Binding(nameof(PidSummaryRow.Type)), Width = 165 });
            summaryGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Cỡ (Size)", "Size"), Binding = new Binding(nameof(PidSummaryRow.SizeText)), Width = 75 });
            summaryGrid.Columns.Add(new DataGridTextColumn { Header = "DN (mm)", Binding = new Binding(nameof(PidSummaryRow.Dn)), Width = 65 });
            summaryGrid.Columns.Add(new DataGridTextColumn { Header = "Piping Spec", Binding = new Binding(nameof(PidSummaryRow.PipingSpec)), Width = 95 });
            summaryGrid.Columns.Add(new DataGridTextColumn { Header = "Rating", Binding = new Binding(nameof(PidSummaryRow.Rating)), Width = 75 });
            summaryGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Số lượng", "Quantity"), Binding = new Binding(nameof(PidSummaryRow.TotalQuantity)), Width = 75 });
            summaryGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Tag tiêu biểu", "Sample Tags"), Binding = new Binding(nameof(PidSummaryRow.TagsPreview)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

            tabs.Items.Add(new TabItem
            {
                Header = UiText.T("1. Tổng hợp MTO (Số lượng theo loại)", "1. MTO Summary"),
                Content = summaryGrid,
            });

            // Tab 2: Chi tiết & Chỉnh sửa
            var detailRoot = new Grid();
            detailRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            detailRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var filterBar = new WrapPanel { Margin = new Thickness(4, 6, 4, 6), VerticalAlignment = VerticalAlignment.Center };
            filterBar.Children.Add(new TextBlock { Text = UiText.T("Tìm:", "Search:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) });
            var txtSearch = new TextBox { Width = 150, Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(0, 0, 10, 4) };
            txtSearch.SetBinding(TextBox.TextProperty, new Binding(nameof(PidScanViewModel.SearchText)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            filterBar.Children.Add(txtSearch);

            var cbCat = new ComboBox { Width = 125, Margin = new Thickness(0, 0, 10, 4) };
            cbCat.Items.Add("All");
            cbCat.Items.Add(nameof(PidItemCategory.Valve));
            cbCat.Items.Add(nameof(PidItemCategory.InlineComponent));
            cbCat.Items.Add(nameof(PidItemCategory.Instrument));
            cbCat.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(PidScanViewModel.CategoryFilter)) { Mode = BindingMode.TwoWay });
            filterBar.Children.Add(cbCat);

            var chkOther = new CheckBox { Content = "By Others", Margin = new Thickness(0, 0, 10, 4), VerticalAlignment = VerticalAlignment.Center };
            chkOther.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(PidScanViewModel.IncludeByOthers)) { Mode = BindingMode.TwoWay });
            filterBar.Children.Add(chkOther);

            var chkHold = new CheckBox { Content = "Hold", Margin = new Thickness(0, 0, 10, 4), VerticalAlignment = VerticalAlignment.Center };
            chkHold.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(PidScanViewModel.IncludeHold)) { Mode = BindingMode.TwoWay });
            filterBar.Children.Add(chkHold);

            var chkLow = new CheckBox { Content = UiText.T("Tin cậy < 0.75", "Conf < 0.75"), Margin = new Thickness(0, 0, 12, 4), VerticalAlignment = VerticalAlignment.Center };
            chkLow.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(PidScanViewModel.LowConfidenceOnly)) { Mode = BindingMode.TwoWay });
            filterBar.Children.Add(chkLow);

            var detailGrid = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                Background = Brushes.White,
            };
            detailGrid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(PidScanViewModel.FilteredItems)));

            detailGrid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = UiText.T("Nhóm", "Category"),
                ItemsSource = Enum.GetValues(typeof(PidItemCategory)),
                SelectedItemBinding = new Binding(nameof(PidItemRow.Category)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                Width = 115,
            });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Loại", "Type"), Binding = new Binding(nameof(PidItemRow.Type)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 125 });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = "Tag", Binding = new Binding(nameof(PidItemRow.Tag)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 85 });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = "Size", Binding = new Binding(nameof(PidItemRow.SizeText)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 58 });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = "DN", Binding = new Binding(nameof(PidItemRow.Dn)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 48 });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = "Line No.", Binding = new Binding(nameof(PidItemRow.LineNumber)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 125 });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = "Spec", Binding = new Binding(nameof(PidItemRow.PipingSpec)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 72 });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = "Rating", Binding = new Binding(nameof(PidItemRow.Rating)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 60 });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Nối", "Conn"), Binding = new Binding(nameof(PidItemRow.EndConnection)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 52 });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = "SL", Binding = new Binding(nameof(PidItemRow.Quantity)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 40 });
            detailGrid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "Scope",
                ItemsSource = Enum.GetValues(typeof(PidScopeStatus)),
                SelectedItemBinding = new Binding(nameof(PidItemRow.ScopeStatus)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                Width = 82,
            });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Trang", "Page"), Binding = new Binding(nameof(PidItemRow.PageNumber)) { Mode = BindingMode.OneWay }, Width = 45, IsReadOnly = true });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Tin cậy", "Conf"), Binding = new Binding(nameof(PidItemRow.Confidence)) { Mode = BindingMode.OneWay, StringFormat = "0.00" }, Width = 55, IsReadOnly = true });
            detailGrid.Columns.Add(new DataGridTextColumn { Header = UiText.T("Ghi chú", "Notes"), Binding = new Binding(nameof(PidItemRow.Notes)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = 160 });

            var btnAddRow = SecondaryButton(UiText.T("+ Thêm dòng", "+ Add Row"));
            btnAddRow.Margin = new Thickness(0, 0, 6, 4);
            btnAddRow.Click += (_, __) => Model.AddManualRow();
            filterBar.Children.Add(btnAddRow);

            var btnDelRow = SecondaryButton(UiText.T("Xóa dòng", "Delete Row"));
            btnDelRow.Margin = new Thickness(0, 0, 6, 4);
            btnDelRow.Click += (_, __) => Model.RemoveRow(detailGrid.SelectedItem as PidItemRow);
            filterBar.Children.Add(btnDelRow);

            var btnNorm = SecondaryButton(UiText.T("Chuẩn hóa PMS", "Normalize PMS"));
            btnNorm.Margin = new Thickness(0, 0, 0, 4);
            btnNorm.Click += (_, __) => Model.NormalizeCurrentWithLibrary();
            filterBar.Children.Add(btnNorm);

            Grid.SetRow(filterBar, 0);
            detailRoot.Children.Add(filterBar);
            Grid.SetRow(detailGrid, 1);
            detailRoot.Children.Add(detailGrid);

            tabs.Items.Add(new TabItem
            {
                Header = UiText.T("2. Chi tiết & Rà soát chỉnh sửa", "2. Detailed List & Review"),
                Content = detailRoot,
            });

            return tabs;
        }

        private Border BuildFooter()
        {
            var outer = new Border
            {
                Background = Brushes.White,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(18, 10, 18, 12),
            };
            var stack = new StackPanel();

            var progress = new ProgressBar { Height = 5, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 0, 0, 8) };
            progress.SetBinding(System.Windows.Controls.Primitives.RangeBase.ValueProperty, new Binding(nameof(PidScanViewModel.ProgressPercent)) { Mode = BindingMode.OneWay });
            stack.Children.Add(progress);

            var warnText = new TextBlock { Foreground = UiTheme.ErrorBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
            warnText.SetBinding(TextBlock.TextProperty, new Binding(nameof(PidScanViewModel.WarningsDisplay)));
            stack.Children.Add(warnText);

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var statusCol = new StackPanel();
            var totals = new TextBlock { FontWeight = FontWeights.SemiBold, Foreground = UiTheme.OnSurfaceBrush, FontSize = 12 };
            totals.SetBinding(TextBlock.TextProperty, new Binding(nameof(PidScanViewModel.TotalsDisplay)));
            statusCol.Children.Add(totals);

            var status = new TextBlock { Foreground = UiTheme.OnSurfaceVariantBrush, FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            status.SetBinding(TextBlock.TextProperty, new Binding(nameof(PidScanViewModel.StatusMessage)));
            statusCol.Children.Add(status);

            Grid.SetColumn(statusCol, 0);
            row.Children.Add(statusCol);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var btnSave = SecondaryButton(UiText.T("Lưu phiên (.json)", "Save Session"));
            btnSave.Margin = new Thickness(8, 0, 0, 0);
            btnSave.SetBinding(IsEnabledProperty, new Binding(nameof(PidScanViewModel.CanExport)));
            btnSave.Click += (_, __) => RunSafe(() => Model.SaveSessionToFile());
            actions.Children.Add(btnSave);

            var btnExcel = PrimaryButton(UiText.T("Xuất Excel (.xlsx)", "Export Excel"));
            btnExcel.Margin = new Thickness(8, 0, 0, 0);
            btnExcel.SetBinding(IsEnabledProperty, new Binding(nameof(PidScanViewModel.CanExport)));
            btnExcel.Click += (_, __) => RunSafe(() => Model.ExportExcel());
            actions.Children.Add(btnExcel);

            var btnPdf = PrimaryButton(UiText.T("Xuất PDF (.pdf)", "Export PDF"));
            btnPdf.Margin = new Thickness(8, 0, 0, 0);
            btnPdf.SetBinding(IsEnabledProperty, new Binding(nameof(PidScanViewModel.CanExport)));
            btnPdf.Click += (_, __) => RunSafe(() => Model.ExportPdf());
            actions.Children.Add(btnPdf);

            var btnClose = SecondaryButton(UiText.T("Đóng", "Close"));
            btnClose.Margin = new Thickness(8, 0, 0, 0);
            btnClose.Click += (_, __) => CloseRequested?.Invoke(this, EventArgs.Empty);
            actions.Children.Add(btnClose);

            Grid.SetColumn(actions, 1);
            row.Children.Add(actions);

            stack.Children.Add(row);
            outer.Child = stack;
            return outer;
        }

        private void RunSafe(Action action)
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Piping Agent P&ID", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private static Button PrimaryButton(string text) => new Button
        {
            Content = text,
            Padding = new Thickness(12, 6, 12, 6),
            FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand,
            Style = UiTheme.CreateRoundedButtonStyle(UiTheme.PrimaryCobaltBrush, UiTheme.PrimaryHoverBrush, Brushes.White, null, new Thickness(0)),
        };

        private static Button SecondaryButton(string text) => new Button
        {
            Content = text,
            Padding = new Thickness(10, 6, 10, 6),
            Cursor = System.Windows.Input.Cursors.Hand,
            Style = UiTheme.CreateRoundedButtonStyle(Brushes.White, UiTheme.SurfaceContainerBrush, UiTheme.OnSurfaceBrush, UiTheme.OutlineVariantBrush, new Thickness(1)),
        };

        private sealed class InverseBoolConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
                => value is bool b ? !b : true;

            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
                => value is bool b ? !b : false;
        }
    }
}
