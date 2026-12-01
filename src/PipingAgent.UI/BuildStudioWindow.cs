using System;
using System.Windows;
using System.Windows.Media;

namespace PipingAgent.UI
{
    /// <summary>
    /// Cửa sổ Modal Studio Dựng Mô hình 3D Tuyến ống (Piping 3D Build Studio), ADR-28.
    /// Cho phép kỹ sư dựng bản vẽ hiện tại hoặc nạp danh sách hàng loạt tệp Isometric (.pdf, .dwg, .dxf)
    /// với cơ chế tự động ghép nối đa tờ liên tục.
    /// </summary>
    public sealed class BuildStudioWindow : Window
    {
        public BuildStudioWindow(BuildStudioViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            DataContext = model;

            Title = UiText.T("Nạp bản vẽ Iso & Dựng mô hình 3D - Piping Agent", "Load Isometric Drawings & Build 3D Model - Piping Agent");
            Width = 880;
            Height = 760;
            MinWidth = 760;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = UiTheme.BgSurfaceBrush;

            var view = new BuildStudioView(model);
            view.CloseRequested += (_, __) => Close();
            view.View3DRequested += (_, __) => model.OpenResultDrawing();
            Content = view;
        }

        public BuildStudioViewModel Model { get; }
    }
}
