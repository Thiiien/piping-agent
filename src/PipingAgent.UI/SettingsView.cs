using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace PipingAgent.UI
{
    public sealed class SettingsView : UserControl
    {
        public SettingsView(SettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            DataContext = model;
            Background = UiTheme.BgSurfaceBrush;
            FontFamily = UiTheme.BodyFont;

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 1. Header
            var headerOuter = new Border
            {
                Background = System.Windows.Media.Brushes.White,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 14, 20, 14)
            };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var badge = new Border
            {
                Width = 36,
                Height = 36,
                Background = UiTheme.PrimaryCobaltBrush,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = new TextBlock
            {
                Text = "⚙",
                FontSize = 18,
                Foreground = System.Windows.Media.Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleRow.Children.Add(badge);

            var titleTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleTexts.Children.Add(new TextBlock
            {
                Text = UiText.T("Cài đặt hệ thống & Ngôn ngữ", "System Settings & Language"),
                FontFamily = UiTheme.DisplayFont,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.OnSurfaceBrush
            });
            titleTexts.Children.Add(new TextBlock
            {
                Text = UiText.T(
                    "Thiết lập ngôn ngữ hiển thị (Tiếng Việt / English), thông số dựng AutoCAD 3D mặc định và hồ sơ hệ thống.",
                    "Configure UI language (Vietnamese / English), default AutoCAD 3D build parameters, and system profile."),
                FontSize = 11.5,
                Foreground = UiTheme.OnSurfaceVariantBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            titleRow.Children.Add(titleTexts);
            headerOuter.Child = titleRow;
            Grid.SetRow(headerOuter, 0);
            root.Children.Add(headerOuter);

            // 2. Body
            var body = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(20, 14, 20, 14)
            };
            var cards = new StackPanel();
            var comboStyle = UiTheme.CreateRoundedComboBoxStyle();
            var textBoxStyle = UiTheme.CreateRoundedTextBoxStyle();
            var outlineBtnStyle = UiTheme.CreateRoundedButtonStyle(
                System.Windows.Media.Brushes.White,
                UiTheme.SurfaceContainerBrush,
                UiTheme.OnSurfaceVariantBrush,
                UiTheme.OutlineVariantBrush,
                new Thickness(1));

            // 2.1 Language Card
            var langStack = new StackPanel();
            langStack.Children.Add(FieldLabel(UiText.T("Ngôn ngữ giao diện (áp dụng ngay cho Ribbon & Studio)", "Interface language (applies immediately to Ribbon & Studio)")));
            langStack.Children.Add(UiTheme.BuildRoundedCombo(
                comboStyle,
                Model.LanguageOptions,
                nameof(LanguageOption.Code),
                nameof(LanguageOption.DisplayName),
                Model,
                nameof(SettingsViewModel.Language)));
            cards.Children.Add(SectionCard(UiText.T("NGÔN NGỮ HIỂN THỊ", "DISPLAY LANGUAGE"), langStack));

            // 2.2 AutoCAD 3D Defaults Card
            var buildStack = new StackPanel();

            buildStack.Children.Add(FieldLabel(UiText.T("Thư mục xuất bản vẽ AutoCAD 3D mặc định", "Default AutoCAD 3D output folder")));
            var outGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            outGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            outGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            outGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var txtOut = new TextBox
            {
                Height = 30,
                FontSize = 12,
                Style = textBoxStyle,
                Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            txtOut.SetBinding(TextBox.TextProperty, new Binding(nameof(SettingsViewModel.DefaultOutputDirectory)) { Mode = BindingMode.TwoWay });
            Grid.SetColumn(txtOut, 0);
            outGrid.Children.Add(txtOut);

            var btnBrowseOut = new Button
            {
                Content = UiText.T("Chọn...", "Browse..."),
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 11.5,
                Style = outlineBtnStyle,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnBrowseOut.Click += (_, __) => Model.BrowseOutputFolder();
            Grid.SetColumn(btnBrowseOut, 2);
            outGrid.Children.Add(btnBrowseOut);
            buildStack.Children.Add(outGrid);

            var specDnGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            specDnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            specDnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            specDnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });

            var specStack = new StackPanel();
            specStack.Children.Add(FieldLabel(UiText.T("Pipe Spec mặc định (AutoCAD 3D)", "Default Pipe Spec (AutoCAD 3D)")));
            specStack.Children.Add(UiTheme.BuildRoundedCombo(
                comboStyle,
                Model.PipeSpecOptions,
                nameof(PipeSpecOption.Code),
                nameof(PipeSpecOption.DisplayName),
                Model,
                nameof(SettingsViewModel.DefaultPipeStandard)));
            Grid.SetColumn(specStack, 0);
            specDnGrid.Children.Add(specStack);

            var dnStack = new StackPanel();
            dnStack.Children.Add(FieldLabel(UiText.T("DN dự phòng", "Fallback DN")));
            var txtDn = new TextBox
            {
                Height = 32,
                FontFamily = UiTheme.MonoFont,
                FontSize = 12,
                Style = textBoxStyle,
                Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            txtDn.SetBinding(TextBox.TextProperty, new Binding(nameof(SettingsViewModel.DefaultDn)) { Mode = BindingMode.TwoWay });
            dnStack.Children.Add(txtDn);
            Grid.SetColumn(dnStack, 2);
            specDnGrid.Children.Add(dnStack);
            buildStack.Children.Add(specDnGrid);

            buildStack.Children.Add(OptionCheck(
                UiText.T("Tự động đọc bảng BOM / MATLIST & Cut Piece List", "Automatically read BOM / MATLIST & Cut Piece List"),
                nameof(SettingsViewModel.ReadBomAndCutList)));
            buildStack.Children.Add(OptionCheck(
                UiText.T("Khớp tọa độ điểm nối tiếp (CONT'D ON / FROM) khi gom tuyến", "Match continuation points (CONT'D ON / FROM) when grouping lines"),
                nameof(SettingsViewModel.MatchContinuations)));
            buildStack.Children.Add(OptionCheck(
                UiText.T("Tự động mở bản vẽ AutoCAD 3D sau khi dựng xong", "Automatically open AutoCAD 3D drawing after build"),
                nameof(SettingsViewModel.AutoOpenResult)));
            buildStack.Children.Add(OptionCheck(
                UiText.T("Hiển thị vòng tròn cổng kết nối (PIPE_PORTS_OPEN)", "Show open port markers (PIPE_PORTS_OPEN layer)"),
                nameof(SettingsViewModel.ShowPortMarkers)));

            cards.Children.Add(SectionCard(UiText.T("MẶC ĐỊNH DỰNG MÔ HÌNH AUTOCAD 3D", "AUTOCAD 3D BUILD DEFAULTS"), buildStack));

            // 2.3 System & Diagnostics Card
            var sysStack = new StackPanel();
            sysStack.Children.Add(FieldLabel(UiText.T("Hồ sơ quy ước CAD mặc định", "Default CAD convention profile")));
            sysStack.Children.Add(UiTheme.BuildRoundedCombo(
                comboStyle,
                Model.ProfileOptions,
                nameof(ProfileOption.Path),
                nameof(ProfileOption.DisplayName),
                Model,
                nameof(SettingsViewModel.DefaultProfilePath)));

            var sysBtnRow = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var btnAgentCfg = new Button
            {
                Content = UiText.T("🤖 Cấu hình AI (PA_AGENTCONFIG)", "🤖 AI Config (PA_AGENTCONFIG)"),
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 11.5,
                Style = outlineBtnStyle,
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnAgentCfg.Click += (_, __) => Model.OpenAgentConfig();
            sysBtnRow.Children.Add(btnAgentCfg);

            var btnLogs = new Button
            {
                Content = UiText.T("📂 Mở thư mục Nhật ký (Logs)", "📂 Open Logs Folder"),
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 11.5,
                Style = outlineBtnStyle,
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnLogs.Click += (_, __) => Model.OpenLogsFolder();
            sysBtnRow.Children.Add(btnLogs);

            var btnLibrary = new Button
            {
                Content = UiText.T("📚 Thư viện Catalog & Spec", "📚 Catalog & Spec Library"),
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 11.5,
                Style = outlineBtnStyle,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnLibrary.Click += (_, __) =>
            {
                Model.OpenLibraryManager();
                CloseRequested?.Invoke(this, EventArgs.Empty);
            };
            sysBtnRow.Children.Add(btnLibrary);
            sysStack.Children.Add(sysBtnRow);

            cards.Children.Add(SectionCard(UiText.T("HỆ THỐNG & CHẨN ĐOÁN", "SYSTEM & DIAGNOSTICS"), sysStack, 0));

            body.Content = cards;
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            // 3. Footer
            var footerBorder = new Border
            {
                Background = UiTheme.SurfaceLowBrush,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(20, 12, 20, 12)
            };
            var footerDock = new DockPanel();

            var btnReset = new Button
            {
                Content = UiText.T("↺ Khôi phục mặc định", "↺ Reset Defaults"),
                Height = 34,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12,
                Style = outlineBtnStyle,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnReset.Click += (_, __) => Model.ResetToDefaults();
            DockPanel.SetDock(btnReset, Dock.Left);
            footerDock.Children.Add(btnReset);

            var btnSave = new Button
            {
                Content = UiText.T("✓ Lưu cài đặt", "✓ Save Settings"),
                Height = 34,
                MinWidth = 135,
                Padding = new Thickness(16, 0, 16, 0),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Style = UiTheme.CreateRoundedButtonStyle(
                    UiTheme.PrimaryCobaltBrush,
                    UiTheme.PrimaryHoverBrush,
                    System.Windows.Media.Brushes.White,
                    null,
                    new Thickness(0)),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnSave.Click += (_, __) =>
            {
                Model.Save();
                SavedRequested?.Invoke(this, EventArgs.Empty);
            };
            DockPanel.SetDock(btnSave, Dock.Right);
            footerDock.Children.Add(btnSave);

            var btnCancel = new Button
            {
                Content = UiText.T("Hủy", "Cancel"),
                Height = 34,
                MinWidth = 80,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12.5,
                Style = outlineBtnStyle,
                Margin = new Thickness(0, 0, 10, 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btnCancel.Click += (_, __) => CloseRequested?.Invoke(this, EventArgs.Empty);
            DockPanel.SetDock(btnCancel, Dock.Right);
            footerDock.Children.Add(btnCancel);

            footerDock.Children.Add(new Grid());
            footerBorder.Child = footerDock;
            Grid.SetRow(footerBorder, 2);
            root.Children.Add(footerBorder);

            Content = root;
        }

        public SettingsViewModel Model { get; }

        public event EventHandler? SavedRequested;

        public event EventHandler? CloseRequested;

        private static TextBlock FieldLabel(string text) => new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiTheme.OnSurfaceVariantBrush,
            Margin = new Thickness(0, 0, 0, 4)
        };

        private static CheckBox OptionCheck(string label, string boundProperty)
        {
            var chk = new CheckBox
            {
                Content = label,
                FontSize = 12,
                Foreground = UiTheme.OnSurfaceBrush,
                Margin = new Thickness(0, 0, 0, 6)
            };
            chk.SetBinding(CheckBox.IsCheckedProperty, new Binding(boundProperty) { Mode = BindingMode.TwoWay });
            return chk;
        }

        private static Border SectionCard(string sectionTitle, UIElement inner, double bottomMargin = 12)
        {
            var container = new StackPanel();
            container.Children.Add(new TextBlock
            {
                Text = sectionTitle,
                FontFamily = UiTheme.DisplayFont,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.PrimaryCobaltBrush,
                Margin = new Thickness(0, 0, 0, 8)
            });
            container.Children.Add(inner);

            return new Border
            {
                Background = System.Windows.Media.Brushes.White,
                BorderBrush = UiTheme.OutlineVariantBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, bottomMargin),
                Child = container
            };
        }
    }
}
