using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Runtime;
using Microsoft.Win32;
using PipingAgent.AutoCAD.Ribbon;
using PipingAgent.AutoCAD.Session;
using PipingAgent.Hosting;
using PipingAgent.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PipingAgent.AutoCAD.Commands
{
    internal sealed class AcadSettingsHost : ISettingsHost
    {
        public SystemSettingsDto LoadSettings()
        {
            var s = AppSettings.Load();
            return new SystemSettingsDto
            {
                Language = s.Language,
                DefaultOutputDirectory = s.DefaultOutputDirectory ?? AppSettings.DefaultOutputDirectoryPath,
                DefaultPipeStandard = s.DefaultPipeStandard,
                DefaultDn = s.DefaultDn,
                AutoOpenResult = s.AutoOpenResult,
                ShowPortMarkers = s.ShowPortMarkers,
                ReadBomAndCutList = s.ReadBomAndCutList,
                MatchContinuations = s.MatchContinuations,
                DefaultProfilePath = s.LastProfile ?? ProfileStore.LastProfilePath() ?? string.Empty
            };
        }

        public void SaveSettings(SystemSettingsDto dto)
        {
            AppSettings.Save(new AppSettings
            {
                Language = dto.Language,
                LastProfile = string.IsNullOrWhiteSpace(dto.DefaultProfilePath) ? null : dto.DefaultProfilePath,
                DefaultOutputDirectory = dto.DefaultOutputDirectory,
                DefaultPipeStandard = dto.DefaultPipeStandard,
                DefaultDn = dto.DefaultDn,
                AutoOpenResult = dto.AutoOpenResult,
                ShowPortMarkers = dto.ShowPortMarkers,
                ReadBomAndCutList = dto.ReadBomAndCutList,
                MatchContinuations = dto.MatchContinuations
            });
        }

        public IReadOnlyList<ProfileOption> GetAvailableProfiles() =>
            ProfileStore.AvailableProfiles()
                .Select(p => new ProfileOption
                {
                    Path = p,
                    DisplayName = Path.GetFileNameWithoutExtension(p)
                })
                .ToList();

        public string? PickFolder(string? initialFolder)
        {
            var dlg = new OpenFileDialog
            {
                Title = UiText.T("Chọn thư mục xuất bản vẽ 3D mặc định", "Select Default 3D Output Folder"),
                Filter = UiText.T("Thư mục|*.thisfolderonly", "Folder|*.thisfolderonly"),
                FileName = UiText.T("Chọn thư mục này", "Select this folder"),
                CheckFileExists = false,
                CheckPathExists = true
            };
            if (!string.IsNullOrWhiteSpace(initialFolder) && Directory.Exists(initialFolder))
            {
                dlg.InitialDirectory = initialFolder;
            }
            return dlg.ShowDialog() == true ? Path.GetDirectoryName(dlg.FileName) : null;
        }

        public void OpenAgentConfig()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            doc?.SendStringToExecute("_.PA_AGENTCONFIG ", true, false, true);
        }

        public void OpenLogsFolder()
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PipingAgent",
                "logs");
            Directory.CreateDirectory(folder);
            try
            {
                Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
            }
            catch { }
        }
    }

    internal static class SettingsCoordinator
    {
        public static void ApplyLanguage(string languageCode, Action<string>? writeLine = null)
        {
            var normalized = AppSettings.NormalizeLanguage(languageCode);
            AppSettings.UpdateLanguage(normalized);
            UiText.SetLanguage(normalized);

            if (PanelHost.IsGuiAvailable())
            {
                try { PipingRibbon.Create(forceRecreate: true); } catch { }
                try { PanelHost.RefreshUiLanguage(); } catch { }
            }

            var msg = normalized == "en"
                ? "Piping Agent: interface language switched to English."
                : "Piping Agent: đã chuyển ngôn ngữ giao diện sang Tiếng Việt.";
            writeLine?.Invoke(msg);
        }
    }

    /// <summary>PA_SETTINGS: mở hộp thoại cài đặt hệ thống và chọn ngôn ngữ (Tiếng Việt / English).</summary>
    public sealed class SettingsCommand : CommandBase
    {
        protected override string Name => "PA_SETTINGS";

        [CommandMethod("PA_SETTINGS")]
        public void OpenSettings() => Execute();

        [CommandMethod("PA_LANG_VI")]
        public void SwitchVietnamese() => ExecuteLanguage("vi");

        [CommandMethod("PA_LANG_EN")]
        public void SwitchEnglish() => ExecuteLanguage("en");

        private static void ExecuteLanguage(string code)
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            SettingsCoordinator.ApplyLanguage(
                code,
                doc != null ? (Action<string>)(msg => doc.Editor.WriteMessage("\n" + msg + "\n")) : null);
        }

        protected override void Run(CommandContext context)
        {
            if (!PanelHost.IsGuiAvailable())
            {
                var current = AppSettings.Load();
                context.Write($"Piping Agent settings: language={current.Language}, output={current.DefaultOutputDirectory}, spec={current.DefaultPipeStandard}, dn={current.DefaultDn}");
                return;
            }

            var host = new AcadSettingsHost();
            var vm = new SettingsViewModel(host)
            {
                OpenLibraryHandler = () => PanelHost.ShowLibraryTab(),
            };
            var win = new SettingsWindow(vm);
            var ok = false;
            try
            {
                ok = Autodesk.AutoCAD.ApplicationServices.Application.ShowModalWindow(win) == true;
            }
            catch
            {
                ok = win.ShowDialog() == true;
            }

            if (ok)
            {
                SettingsCoordinator.ApplyLanguage(vm.Language, context.Write);
            }
        }
    }
}
