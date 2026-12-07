using System;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Input;
using Autodesk.Windows;
using PipingAgent.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PipingAgent.AutoCAD.Ribbon
{
    /// <summary>
    /// Thẻ ribbon "Piping Agent" theo quy ước của ribbon AutoCAD: nút lớn 32 px chữ dưới cho lệnh chính, nút nhỏ 16 px chữ bên
    /// xếp cột ba hàng cho lệnh phụ, nút tách cho lệnh có chế độ, chú thích có tiêu đề và phần mở rộng, phím tắt KeyTip, biểu
    /// tượng đổi theo COLORTHEME. Nút chỉ gửi tên lệnh vào dòng lệnh nên mọi lệnh vẫn chạy được bằng tay. Ribbon chưa sẵn
    /// sàng lúc nạp plug-in thì chờ <see cref="ComponentManager.ItemInitialized"/>; đổi workspace làm mất thẻ thì tạo lại.
    /// Chỉ gọi khi có giao diện, accoreconsole không có AdWindows.
    /// </summary>
    public static class PipingRibbon
    {
        public const string TabId = "PIPINGAGENT_TAB";

        private sealed class Spec
        {
            public string Command = string.Empty;
            public string Icon = string.Empty;
            public string Title = string.Empty;
            public string Tip = string.Empty;
            public string More = string.Empty;
            public string KeyTip = string.Empty;
        }

        private sealed class Action
        {
            public string Command = string.Empty;
        }

        private static readonly List<(RibbonItem Item, string Icon)> Themed = new List<(RibbonItem, string)>();
        private static bool _hooked;

        /// <summary>Gọi từ Initialize khi có giao diện. An toàn gọi nhiều lần.</summary>
        public static void Install()
        {
            if (ComponentManager.Ribbon != null)
            {
                Create();
            }
            else if (!_hooked)
            {
                ComponentManager.ItemInitialized += OnItemInitialized;
            }

            if (!_hooked)
            {
                AcApp.SystemVariableChanged += (s, e) =>
                {
                    // Đổi workspace dựng lại ribbon và làm mất thẻ; đổi theme thì chỉ vẽ lại biểu tượng.
                    if (string.Equals(e.Name, "WSCURRENT", StringComparison.OrdinalIgnoreCase)) Create();
                    else if (string.Equals(e.Name, "COLORTHEME", StringComparison.OrdinalIgnoreCase)) Retheme();
                };
                _hooked = true;
            }
        }

        private static void OnItemInitialized(object? sender, RibbonItemEventArgs e)
        {
            if (ComponentManager.Ribbon == null) return;
            ComponentManager.ItemInitialized -= OnItemInitialized;
            Create();
        }

        public static void Create(bool forceRecreate = false)
        {
            var ribbon = ComponentManager.Ribbon;
            if (ribbon == null) return;
            var existing = ribbon.FindTab(TabId);
            if (existing != null)
            {
                if (!forceRecreate) return;
                ribbon.Tabs.Remove(existing);
            }

            Themed.Clear();
            var tab = new RibbonTab { Title = "Piping Agent", Id = TabId, KeyTip = "PA" };

            // Trợ lý AI: trung tâm tương tác thông minh và điều khiển chính.
            var ai = Panel(UiText.T("Trợ lý AI", "AI Assistant"));
            ai.Items.Add(Large(new Spec
            {
                Command = "PA_ASK", Icon = "ask",
                Title = UiText.T("Trò chuyện\nAI", "AI\nChat"), KeyTip = "AI",
                Tip = UiText.T("Trò chuyện và hỏi đáp AI thông minh về bản vẽ CAD hiện tại.", "Ask AI about the active CAD drawing and piping model."),
                More = UiText.T("Hỗ trợ tìm kiếm phụ kiện, thống kê van, kiểm tra xung đột tuyến ống và tương tác thông minh qua máy chủ Live CAD Bridge.", "Supports searching fittings, counting valves, checking clashes and live interaction via Live CAD Bridge."),
            }));
            ai.Items.Add(Large(new Spec
            {
                Command = "PA_PANEL", Icon = "panel",
                Title = UiText.T("Bảng\nđiều khiển", "Control\nPanel"), KeyTip = "BD",
                Tip = UiText.T("Mở bảng điều khiển: Tổng quan, Vấn đề, Tuyến ống, Hồ sơ, Nhật ký và Trò chuyện.", "Open control panel: Overview, Issues, Lines, Profile, Log and Chat."),
                More = UiText.T("Bấm một dòng ở thẻ Tuyến ống hoặc Vấn đề thì bản vẽ sẽ tự động phóng tới và tô sáng đối tượng.", "Click a row in Lines or Issues to zoom and highlight objects in the drawing."),
            }));
            ai.Items.Add(Column(
                new Spec
                {
                    Command = "PA_AGENTCONFIG", Icon = "config",
                    Title = UiText.T("Cấu hình AI", "AI Config"), KeyTip = "CH",
                    Tip = UiText.T("Cấu hình điểm cuối LLM, mô hình AI (Hermes / OpenAI / Ollama) và khóa API.", "Configure LLM endpoint, AI model (Hermes / OpenAI / Ollama) and API key.")
                },
                new Spec
                {
                    Command = "PA_MCP", Icon = "mcp",
                    Title = UiText.T("Cầu nối MCP", "MCP Bridge"), KeyTip = "MC",
                    Tip = UiText.T("Kiểm tra trạng thái máy chủ Live CAD Bridge (MCP) kết nối trực tiếp với AI Agent.", "Inspect Live CAD Bridge (MCP) server status connected to AI Agent."),
                    More = UiText.T("Hiển thị trạng thái kênh Named Pipe, số đối tượng trong bộ nhớ và mô hình IR.", "Shows Named Pipe status, indexed entities and IR model summary.")
                }));
            tab.Panels.Add(new RibbonPanel { Source = ai });

            // Isometric sang 3D: luồng chính của sản phẩm.
            var iso = Panel(UiText.T("Isometric sang 3D", "Isometric to 3D"));
            iso.Items.Add(Large(new Spec
            {
                Command = "PA_ISO", Icon = "iso",
                Title = UiText.T("Đọc tờ\nISO", "Read\nISO"), KeyTip = "DI",
                Tip = UiText.T("Đọc tờ isometric DWG, DXF hoặc PDF, kiểm kê và nạp IR.", "Read isometric DWG, DXF or PDF sheet, audit and load IR."),
                More = UiText.T("Enter để lấy tờ đang mở. Bản kiểm kê ghi cạnh tờ iso dưới tên <tờ>.kiem-ke.md. Chỉ dựng 3D khi kiểm kê không còn thiếu.", "Press Enter for active drawing. Inventory written next to sheet; build 3D when checks pass."),
            }));
            iso.Items.Add(Large(new Spec
            {
                Command = "PA_BUILD", Icon = "build",
                Title = UiText.T("Dựng 3D\nStudio", "Build 3D\nStudio"), KeyTip = "D3",
                Tip = UiText.T("Mở Piping 3D Build Studio để dựng mô hình tuyến ống từ bản vẽ hiện tại hoặc danh sách tệp Isometric.", "Open Piping 3D Build Studio to build 3D piping from active drawing or Isometric batch files."),
                More = UiText.T("Hỗ trợ chọn nhiều tệp (.pdf, .dwg, .dxf), tự động gom nhóm và ghép nối tuyến đa tờ liên tục.", "Supports batch .pdf/.dwg/.dxf files with automatic line grouping and multi-sheet stitching."),
            }));
            iso.Items.Add(Column(
                new Spec
                {
                    Command = "PA_PORT", Icon = "port",
                    Title = UiText.T("Cổng nối", "Ports"), KeyTip = "CN",
                    Tip = UiText.T("Chọn một khối hoặc vòng cổng để xem nối với khối nào.", "Select a block or port ring to inspect connected components."),
                    More = UiText.T("Vòng xanh là cổng đã nối, vòng đỏ là cổng hở.", "Green ring = connected port, Red ring = open port.")
                },
                new Spec
                {
                    Command = "PA_BUILDIR", Icon = "ir",
                    Title = UiText.T("Nạp IR", "Load IR"), KeyTip = "IR",
                    Tip = UiText.T("Nạp tệp IR JSON, ví dụ bản gộp nhiều tờ từ iso-merge.", "Load an IR JSON file, such as a multi-sheet output from iso-merge.")
                }));
            tab.Panels.Add(new RibbonPanel { Source = iso });

            // Bóc tách MTO từ P&ID: dùng AI Vision + OCR đọc sơ đồ P&ID và xuất Excel/PDF.
            var pid = Panel("P&ID");
            pid.Items.Add(Large(new Spec
            {
                Command = "PA_PID", Icon = "pid",
                Title = UiText.T("Quét\nP&ID", "Scan\nP&ID"), KeyTip = "PD",
                Tip = UiText.T("Mở cửa sổ bóc tách van, phụ kiện nội tuyến và khí cụ từ bản vẽ P&ID (PDF/ảnh).", "Open P&ID MTO extraction modal to scan valves, inline components and instruments."),
                More = UiText.T("Tự phân loại trang bìa/Legend/Sơ đồ, quét AI Vision + OCR, cho phép rà soát chỉnh sửa và xuất Excel/PDF.", "Triages Cover/Legend/Diagram pages, runs AI Vision + OCR, allows inline review and exports Excel/PDF."),
            }));
            tab.Panels.Add(new RibbonPanel { Source = pid });

            // Mặt bằng 2D: chức năng phụ, giữ nguyên quy trình Nhận diện, Kiểm tra, Sửa.
            var plan = Panel(UiText.T("Mặt bằng", "2D Plan"));
            plan.Items.Add(Split(new Spec
            {
                Command = "PA_CONVERT", Icon = "convert",
                Title = UiText.T("Nhận\ndiện", "Scan\nPlan"), KeyTip = "ND",
                Tip = UiText.T("Nhận diện tuyến ống trên mặt bằng 2D theo hồ sơ quy ước đang chọn.", "Recognize 2D plan piping runs using the active convention profile."),
                More = UiText.T("Bấm nút để quét cả bản vẽ. Mũi tên để quét trong một cửa sổ chọn.", "Click to scan the whole drawing; click arrow to scan inside a selection window."),
            }, new[]
            {
                new Spec { Command = "PA_CONVERT", Icon = "convert", Title = UiText.T("Cả bản vẽ", "Whole Drawing"), Tip = UiText.T("Quét toàn bộ bản vẽ hoặc tập đối tượng đã chọn.", "Scan entire drawing or current selection.") },
                new Spec { Command = "PA_SCANWINDOW", Icon = "scanwindow", Title = UiText.T("Trong cửa sổ", "Window Selection"), Tip = UiText.T("Chọn hai góc, chỉ quét trong cửa sổ đó.", "Pick two corners to scan only within window.") },
            }));
            plan.Items.Add(Large(new Spec
            {
                Command = "PA_CHECK", Icon = "check",
                Title = UiText.T("Kiểm\ntra", "Check\nRules"), KeyTip = "KT",
                Tip = UiText.T("Chạy lại bộ luật và liệt kê vấn đề theo luật.", "Re-run validation rules and list detected issues."),
                More = UiText.T("Vấn đề mức chặn khoá lệnh Dựng 3D cho tới khi được sửa hoặc bỏ qua có lý do.", "Blocker issues lock 3D build until fixed or waived with a reason."),
            }));
            plan.Items.Add(Column(
                new Spec { Command = "PA_FIX", Icon = "fix", Title = UiText.T("Sửa", "Fix"), KeyTip = "SU", Tip = UiText.T("Sửa kết quả nhận diện: nhãn, DN, cao độ, nút, cấu kiện, nối, tách.", "Fix recognition results: tags, DN, elevations, nodes, components.") },
                new Spec { Command = "PA_WAIVE", Icon = "waive", Title = UiText.T("Miễn trừ", "Waive"), KeyTip = "MT", Tip = UiText.T("Bỏ qua một vấn đề kèm lý do, lưu trong tệp phiên.", "Waive a rule issue with reason and save in session.") },
                new Spec { Command = "PA_RERUN", Icon = "rerun", Title = UiText.T("Chạy lại", "Re-run"), KeyTip = "CL", Tip = UiText.T("Chạy lại nhận diện với các quyết định đã lưu.", "Re-run recognition applying saved overrides.") }));
            tab.Panels.Add(new RibbonPanel { Source = plan });

            // Tiện ích: thư viện Catalog/Spec, kiểm tra hệ thống và làm mới Ribbon.
            var tools = Panel(UiText.T("Tiện ích", "Utilities"));
            tools.Items.Add(Column(
                new Spec { Command = "PA_LIBRARY", Icon = "panel", Title = UiText.T("Thư viện Spec", "Catalog & Spec"), KeyTip = "TV", Tip = UiText.T("Mở thẻ Thư viện để nạp tài liệu Catalog, Piping Spec (PMS) và Shape (JSON/CSV/XLSX/PDF).", "Open Library tab to import Catalog, Piping Spec (PMS) and Shape files.") },
                new Spec { Command = "PA_HELLO", Icon = "hello", Title = UiText.T("Kiểm tra hệ thống", "System Check"), KeyTip = "HT", Tip = UiText.T("In phiên bản plug-in, môi trường thực thi và đường dẫn nhật ký.", "Print plug-in version, runtime environment and log path.") },
                new Spec { Command = "PA_RIBBON", Icon = "rerun", Title = UiText.T("Làm mới Ribbon", "Refresh Ribbon"), KeyTip = "RB", Tip = UiText.T("Hiện lại thẻ ribbon Piping Agent nếu bị mất sau khi đổi workspace.", "Restore the Piping Agent ribbon tab after workspace changes.") }));
            tab.Panels.Add(new RibbonPanel { Source = tools });

            // Cài đặt: cài đặt hệ thống và chọn ngôn ngữ Việt / Anh.
            var settings = Panel(UiText.T("Cài đặt", "Settings"));
            settings.Items.Add(Large(new Spec
            {
                Command = "PA_SETTINGS", Icon = "config",
                Title = UiText.T("Cài đặt\nhệ thống", "System\nSettings"), KeyTip = "CD",
                Tip = UiText.T("Mở Cài đặt hệ thống: chọn ngôn ngữ, thư mục xuất mặc định, Pipe Spec, DN dự phòng và hồ sơ.", "Open System Settings: language, default output folder, Pipe Spec, fallback DN and profile."),
                More = UiText.T("Thay đổi ngôn ngữ được lưu và áp dụng ngay lập tức cho thanh Ribbon, Studio và Bảng điều khiển.", "Language changes are persisted and applied immediately across Ribbon, Studio and Control Panel."),
            }));
            settings.Items.Add(Split(new Spec
            {
                Command = UiText.IsEnglish ? "PA_LANG_EN" : "PA_LANG_VI",
                Icon = "lang",
                Title = UiText.T("Ngôn ngữ\n(Tiếng Việt)", "Language\n(English)"),
                KeyTip = "LG",
                Tip = UiText.T("Chuyển đổi nhanh ngôn ngữ hiển thị giữa Tiếng Việt và Tiếng Anh.", "Switch UI language between Vietnamese and English."),
                More = UiText.T("Bấm mũi tên để chọn Tiếng Việt (PA_LANG_VI) hoặc English (PA_LANG_EN).", "Click arrow to choose Tiếng Việt (PA_LANG_VI) or English (PA_LANG_EN)."),
            }, new[]
            {
                new Spec
                {
                    Command = "PA_LANG_VI", Icon = "lang",
                    Title = "Tiếng Việt (VI)" + (!UiText.IsEnglish ? " ✓" : string.Empty),
                    Tip = "Chuyển giao diện Piping Agent sang Tiếng Việt (PA_LANG_VI)."
                },
                new Spec
                {
                    Command = "PA_LANG_EN", Icon = "lang",
                    Title = "English (EN)" + (UiText.IsEnglish ? " ✓" : string.Empty),
                    Tip = "Switch Piping Agent interface to English (PA_LANG_EN)."
                },
            }));
            tab.Panels.Add(new RibbonPanel { Source = settings });

            ribbon.Tabs.Add(tab);
        }

        private static RibbonPanelSource Panel(string title) => new RibbonPanelSource { Title = title };

        private static RibbonButton Large(Spec s)
        {
            var b = new RibbonButton();
            Fill(b, s);
            b.Size = RibbonItemSize.Large;
            b.Orientation = Orientation.Vertical;
            return b;
        }

        private static RibbonButton Small(Spec s)
        {
            var b = new RibbonButton();
            Fill(b, s);
            b.Size = RibbonItemSize.Standard;
            b.Orientation = Orientation.Horizontal;
            return b;
        }

        /// <summary>Nút tách: phần trên chạy chế độ mặc định, mũi tên mở danh sách các chế độ.</summary>
        private static RibbonSplitButton Split(Spec main, Spec[] options)
        {
            var b = new RibbonSplitButton
            {
                IsSplit = true,
                IsSynchronizedWithCurrentItem = false,
                ListStyle = RibbonSplitButtonListStyle.List,
                ListImageSize = RibbonImageSize.Standard,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
            };
            Fill(b, main);
            foreach (var o in options)
            {
                var item = new RibbonButton { ShowText = true, ShowImage = true, Size = RibbonItemSize.Standard, Orientation = Orientation.Horizontal };
                Fill(item, o);
                b.Items.Add(item);
            }

            return b;
        }

        /// <summary>Cột nút nhỏ tối đa ba hàng, như các panel chuẩn của AutoCAD.</summary>
        private static RibbonRowPanel Column(params Spec[] specs)
        {
            var row = new RibbonRowPanel();
            for (var i = 0; i < specs.Length; i++)
            {
                if (i > 0) row.Items.Add(new RibbonRowBreak());
                row.Items.Add(Small(specs[i]));
            }

            return row;
        }

        private static void Fill(RibbonButton b, Spec s)
        {
            var theme = CurrentPalette();
            b.Id = "PA_RIBBON_" + s.Command;
            b.Name = s.Command;
            b.Text = s.Title;
            b.ShowText = true;
            b.ShowImage = true;
            b.KeyTip = s.KeyTip;
            b.LargeImage = RibbonIcons.Render(s.Icon, theme, 32);
            b.Image = RibbonIcons.Render(s.Icon, theme, 16);
            b.ToolTip = new RibbonToolTip
            {
                Title = s.Title.Replace('\n', ' '),
                Content = s.Tip,
                ExpandedContent = s.More.Length > 0 ? s.More : null,
                Command = s.Command,
                IsHelpEnabled = false,
            };
            b.CommandParameter = new Action { Command = s.Command };
            b.CommandHandler = new SendCommand();
            Themed.Add((b, s.Icon));
        }

        private static RibbonIcons.Palette CurrentPalette()
        {
            try
            {
                var v = AcApp.GetSystemVariable("COLORTHEME");
                if (v != null && Convert.ToInt32(v) == 0) return RibbonIcons.Palette.Dark;
            }
            catch
            {
                // Không đọc được thì coi là nền sáng.
            }

            return RibbonIcons.Palette.Light;
        }

        private static void Retheme()
        {
            var theme = CurrentPalette();
            foreach (var (item, icon) in Themed)
            {
                if (item is RibbonButton b)
                {
                    b.LargeImage = RibbonIcons.Render(icon, theme, 32);
                    b.Image = RibbonIcons.Render(icon, theme, 16);
                }
            }
        }

        /// <summary>Gửi lệnh vào dòng lệnh của bản vẽ đang mở, như người dùng gõ. Chế độ, nếu có, được đặt sẵn cho lệnh.</summary>
        private sealed class SendCommand : ICommand
        {
            public event EventHandler? CanExecuteChanged { add { } remove { } }

            public bool CanExecute(object? parameter) => true;

            public void Execute(object? parameter)
            {
                var action = parameter as Action ?? (parameter as RibbonButton)?.CommandParameter as Action;
                var doc = AcApp.DocumentManager.MdiActiveDocument;
                if (doc == null || action == null) return;
                doc.SendStringToExecute("_." + action.Command + " ", true, false, true);
            }
        }
    }
}
