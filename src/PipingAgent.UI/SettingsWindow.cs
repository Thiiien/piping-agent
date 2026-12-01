using System;
using System.Windows;

namespace PipingAgent.UI
{
    /// <summary>Cửa sổ Modal Cài đặt hệ thống & chọn ngôn ngữ (PA_SETTINGS).</summary>
    public sealed class SettingsWindow : Window
    {
        public SettingsWindow(SettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            DataContext = model;

            Title = UiText.T("Cài đặt hệ thống - Piping Agent", "System Settings - Piping Agent");
            Width = 640;
            Height = 620;
            MinWidth = 540;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = UiTheme.BgSurfaceBrush;

            var view = new SettingsView(model);
            view.SavedRequested += (_, __) =>
            {
                DialogResult = true;
                Close();
            };
            view.CloseRequested += (_, __) =>
            {
                DialogResult = false;
                Close();
            };
            Content = view;
        }

        public SettingsViewModel Model { get; }
    }
}
