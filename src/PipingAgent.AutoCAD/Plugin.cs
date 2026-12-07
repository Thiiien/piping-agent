using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.Runtime;
using PipingAgent.Core.Diagnostics;
// Dùng Core.Application thay vì Application để plug-in nạp được cả trong accoreconsole,
// nơi không có AcMgd.dll. Xem NFR-MNT-07.
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(PipingAgent.AutoCAD.PluginApp))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.HelloCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.ScanCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.ScanWindowCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.PanelCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.LibraryCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.BuildCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.CheckCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.FixCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.WaiveCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.RerunCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.BuildIrCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.IsoCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.PortCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.RibbonCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.AskCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.AgentConfigCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.DoctorCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.McpBridgeCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.SettingsCommand))]
[assembly: CommandClass(typeof(PipingAgent.AutoCAD.Commands.PidCommand))]

namespace PipingAgent.AutoCAD
{
    /// <summary>Điểm vào của plug-in. AutoCAD gọi khi nạp tệp DLL. Mở nhật ký phiên và đóng khi thoát.</summary>
    public sealed class PluginApp : IExtensionApplication
    {
        public static string Version => typeof(PluginApp).Assembly.GetName().Version?.ToString() ?? "0";

        /// <summary>Mã định danh luồng chính của AutoCAD UI/Command context.</summary>
        public static int MainThreadId { get; private set; }

        /// <summary>Nhật ký của phiên hiện tại. Null nếu không mở được tệp nhật ký, khi đó lệnh vẫn chạy.</summary>
        public static JsonLineLogger? Log { get; private set; }

        public static string? LogPath { get; private set; }

        /// <summary>Phiên theo từng bản vẽ đang mở, S2-15. Null trước khi khởi tạo xong.</summary>
        public static Session.SessionManager? Sessions { get; private set; }

        /// <summary>Máy chủ Live CAD Bridge phục vụ MCP Server và Hermes Agent, S21-01.</summary>
        public static Session.LiveCadBridgeServer? LiveBridge { get; private set; }

        public void Initialize()
        {
            MainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent", "logs");
                Directory.CreateDirectory(folder);
                LogPath = Path.Combine(folder, "pipingagent-" + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".jsonl");
                var writer = new StreamWriter(new FileStream(LogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite));
                Log = new JsonLineLogger(writer, "AutoCAD " + AcApp.Version, RuntimeInformation.FrameworkDescription);
            }
            catch (System.Exception)
            {
                Log = null;
            }

            try
            {
                PipingAgent.UI.UiText.SetLanguage(PipingAgent.Hosting.AppSettings.Load().Language);
            }
            catch { }

            Sessions = new Session.SessionManager();
            try
            {
                LiveBridge = new Session.LiveCadBridgeServer();
                LiveBridge.Start();
            }
            catch (System.Exception ex)
            {
                Log?.Error("live_bridge_start_failed", ex, null);
            }

            if (Commands.PanelHost.IsGuiAvailable())
            {
                try { InstallRibbon(); }
                catch (System.Exception ex) { Log?.Error("ribbon_failed", ex, null); }
            }

            var doc = AcApp.DocumentManager.MdiActiveDocument;
            doc?.Editor.WriteMessage($"\nPiping Agent {Version} đã nạp. Lệnh: PA_ISO, PA_BUILD, PA_BUILDIR, PA_PORT, PA_PID, PA_CONVERT, PA_SCAN, PA_SCANWINDOW, PA_CHECK, PA_FIX, PA_WAIVE, PA_RERUN, PA_PANEL, PA_LIBRARY, PA_ASK, PA_AGENTCONFIG, PA_DOCTOR, PA_MCP, PA_SETTINGS, PA_LANG_VI, PA_LANG_EN, PA_RIBBON, PA_HELLO.\n");
        }

        /// <summary>Tách riêng để JIT không nạp AdWindows trong accoreconsole.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void InstallRibbon() => Ribbon.PipingRibbon.Install();

        public void Terminate()
        {
            LiveBridge?.Dispose();
            LiveBridge = null;
            Sessions?.Dispose();
            Sessions = null;
            Log?.Dispose();
            Log = null;
        }
    }
}
