using System;
using System.Windows;

namespace PipingAgent.UI
{
    /// <summary>
    /// Cửa sổ Modal bóc tách MTO từ bản vẽ P&amp;ID (ADR-0057).
    /// </summary>
    public sealed class PidScanWindow : Window
    {
        public PidScanWindow(PidScanViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            DataContext = model;

            Title = UiText.T("Bóc tách MTO từ P&ID - Piping Agent", "P&ID MTO Scanner - Piping Agent");
            Width = 1080;
            Height = 760;
            MinWidth = 860;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = UiTheme.BgSurfaceBrush;

            var view = new PidScanView(model);
            view.CloseRequested += (_, __) => Close();
            Content = view;
        }

        public PidScanViewModel Model { get; }
    }
}
