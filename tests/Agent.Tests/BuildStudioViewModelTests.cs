using System;
using System.Collections.Generic;
using System.IO;
using PipingAgent.UI;
using Xunit;

namespace Agent.Tests
{
    [Collection("UiLanguage")]
    public class BuildStudioViewModelTests
    {
        private class FakeBuildStudioHost : IBuildStudioHost
        {
            public bool HasActiveModel { get; set; } = true;
            public string ActiveDrawingName { get; set; } = "Drawing1.dwg";
            public bool ActiveBuildCalled { get; private set; }
            public bool BatchBuildCalled { get; private set; }
            public bool? LastActiveShowPortMarkers { get; private set; }
            public BatchBuildConfig? LastBatchConfig { get; private set; }

            public BuildStudioResult BuildActiveDrawing(bool intoNewDrawing, bool showPortMarkers)
            {
                ActiveBuildCalled = true;
                LastActiveShowPortMarkers = showPortMarkers;
                return new BuildStudioResult { Success = true, Message = "Dựng thành công" };
            }

            public BuildStudioResult BuildBatch(
                IReadOnlyList<BatchFileItem> items,
                BatchBuildConfig config,
                Action<int, int, string> progress,
                Action<string> log)
            {
                BatchBuildCalled = true;
                LastBatchConfig = config;
                foreach (var item in items)
                {
                    item.Status = "Hoàn tất";
                    item.SegmentCount = 5;
                }
                progress(items.Count, items.Count, "Hoàn tất");
                log("Đã dựng xong.");
                return new BuildStudioResult
                {
                    Success = true,
                    Message = "Hoàn tất kiểm thử",
                    TotalSegments = items.Count * 5,
                    SucceededFiles = items.Count
                };
            }

            public List<ScannedComponentItem> ComponentsList { get; set; } = new List<ScannedComponentItem>();
            public IReadOnlyList<ScannedComponentItem> GetActiveComponents() => ComponentsList;
            public void UpdateActiveComponent(ScannedComponentItem item)
            {
                var existing = ComponentsList.Find(c => c.Id == item.Id);
                if (existing != null)
                {
                    existing.Tag = item.Tag;
                    existing.Dn = item.Dn;
                    existing.Od = item.Od;
                    existing.Length = item.Length;
                }
            }

            public void OpenDrawing(string dwgPath) { }
            public void OpenFolder(string folderPath) { }
            public void Present3D() { }
            public string? PickFolder(string? initialFolder) => "C:\\TestOutput";
            public string[]? PickFiles(string filter) => null;
            public QuickScanInfo? QuickScanFile(string filePath) => null;
        }

        [Fact]
        public void ViewModel_Initializes_WithActiveDrawingMode_WhenModelPresent()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = true };
            var vm = new BuildStudioViewModel(host);

            Assert.True(vm.IsActiveDrawingMode);
            Assert.False(vm.IsBatchMode);
            Assert.True(vm.CanBuild);
        }

        [Fact]
        public void ViewModel_Initializes_WithBatchMode_WhenNoModel()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = false };
            var vm = new BuildStudioViewModel(host);

            Assert.False(vm.IsActiveDrawingMode);
            Assert.True(vm.IsBatchMode);
            Assert.False(vm.CanBuild); // Không có tệp nào
        }

        [Fact]
        public void AddFiles_ParsesFormat_LineTag_AndSheetNumber()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = false };
            var vm = new BuildStudioViewModel(host);

            // Tạo các file tạm thật để AddFiles không bỏ qua
            var tempDir = Path.Combine(Path.GetTempPath(), "PA_Test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var file1 = Path.Combine(tempDir, "LIN-25A-1147-01.pdf");
                var file2 = Path.Combine(tempDir, "LIN-25A-1147-02.pdf");
                var file3 = Path.Combine(tempDir, "3E204-1-250A-SUS-Sheet1.DWG");

                File.WriteAllText(file1, "dummy");
                File.WriteAllText(file2, "dummy");
                File.WriteAllText(file3, "dummy");

                vm.AddFiles(new[] { file1, file2, file3 });

                Assert.Equal(3, vm.Files.Count);
                Assert.True(vm.CanBuild);

                var item1 = vm.Files[0];
                Assert.Equal("LIN-25A-1147-01.pdf", item1.FileName);
                Assert.Equal("PDF", item1.Format);
                Assert.Equal("LIN-25A-1147", item1.LineTag);
                Assert.Equal(1, item1.SheetNumber);

                var item2 = vm.Files[1];
                Assert.Equal("LIN-25A-1147", item2.LineTag);
                Assert.Equal(2, item2.SheetNumber);

                var item3 = vm.Files[2];
                Assert.Equal("DWG", item3.Format);
                Assert.Equal("3E204-1-250A-SUS", item3.LineTag);
                Assert.Equal(1, item3.SheetNumber);

                // Test remove
                vm.SelectedItem = item2;
                vm.RemoveFile(item2);
                Assert.Equal(2, vm.Files.Count);
                Assert.Null(vm.SelectedItem);

                vm.RemoveFile(item1);
                vm.RemoveFile(item3);
                Assert.Empty(vm.Files);
                Assert.False(vm.CanBuild);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void StartBuild_ExecutesBatch_WhenInBatchMode()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = false };
            var vm = new BuildStudioViewModel(host);

            var tempFile = Path.GetTempFileName();
            try
            {
                vm.AddFiles(new[] { tempFile });
                vm.StartBuild();

                Assert.True(host.BatchBuildCalled);
                Assert.Equal(1.0, vm.ProgressValue);
                Assert.Contains("Dựng thành công", vm.ProgressText);
                Assert.True(vm.IsBuildFinished);
                Assert.True(vm.BuildSucceeded);
                Assert.Equal(5, vm.TotalSegmentsBuilt);
                Assert.Contains("1/1", vm.ResultMessage);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [Fact]
        public void StartBuild_ActiveDrawingMode_CompletesSuccessfully()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = true };
            var vm = new BuildStudioViewModel(host);

            vm.StartBuild();

            Assert.True(host.ActiveBuildCalled);
            Assert.True(vm.IsBuildFinished);
            Assert.True(vm.BuildSucceeded);
            Assert.Equal(1.0, vm.ProgressValue);
            Assert.Contains("thành công", vm.ProgressText);
        }

        [Fact]
        public void ViewModel_LoadsAndUpdates_ScannedComponentInventory()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = true };
            host.ComponentsList.Add(new ScannedComponentItem
            {
                Index = 1,
                Id = "comp-001",
                Type = "Côn thu đồng tâm",
                Tag = "CR_1-2_1-4_HYLOK",
                Dn = 15,
                Od = 12.7,
                Length = 26.0,
                Position = "83.0, 1528.4, 795.8",
                PortsSummary = "Port A (DN15, OD12.7) -> Port B (DN8, OD6.4)"
            });

            var vm = new BuildStudioViewModel(host);

            Assert.True(vm.HasComponents);
            Assert.Single(vm.Components);
            Assert.Equal("1 cấu kiện đã quét", vm.ComponentsBadge);

            var comp = vm.Components[0];
            Assert.Equal("CR_1-2_1-4_HYLOK", comp.Tag);
            Assert.Equal(26.0, comp.Length);

            // Edit component in grid
            comp.Length = 30.0;
            comp.Tag = "CR_CUSTOM";
            vm.UpdateComponent(comp);

            Assert.Equal(30.0, host.ComponentsList[0].Length);
            Assert.Equal("CR_CUSTOM", host.ComponentsList[0].Tag);
        }

        [Fact]
        public void ShowPortMarkers_DefaultsToFalse_AndPropagatesToHost()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = true };
            var vm = new BuildStudioViewModel(host);

            Assert.False(vm.ShowPortMarkers);
            vm.StartBuild();
            Assert.False(host.LastActiveShowPortMarkers);

            vm.ShowPortMarkers = true;
            vm.IsBatchMode = true;
            var tempFile = Path.GetTempFileName();
            try
            {
                vm.AddFiles(new[] { tempFile });
                vm.StartBuild();
                Assert.True(host.LastBatchConfig?.ShowPortMarkers);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task ConfigFlags_And_QuickScan_PropagateCleanly()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = false };
            var vm = new BuildStudioViewModel(host);

            Assert.Equal("AUTO", vm.PipeStandard);
            Assert.True(vm.ReadBomAndCutList);
            Assert.True(vm.MatchContinuations);

            vm.PipeStandard = "ASTM-A269";
            vm.ReadBomAndCutList = false;
            vm.MatchContinuations = false;

            var tempFile = Path.GetTempFileName();
            try
            {
                vm.AddFiles(new[] { tempFile });
                await System.Threading.Tasks.Task.Delay(50);
                await vm.StartBuildAsync();

                Assert.Equal("ASTM-A269", host.LastBatchConfig?.PipeStandard);
                Assert.False(host.LastBatchConfig?.ReadBomAndCutList);
                Assert.False(host.LastBatchConfig?.MatchContinuations);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task ResultCard_Visibility_Requires_LeftClick_On_CompletedItem_In_BatchMode()
        {
            var host = new FakeBuildStudioHost { HasActiveModel = false };
            var vm = new BuildStudioViewModel(host);

            Assert.True(vm.IsBatchMode);
            Assert.False(vm.CanViewSelectedResult);

            var tempFile = Path.GetTempFileName();
            try
            {
                vm.AddFiles(new[] { tempFile });
                await System.Threading.Tasks.Task.Delay(50);

                // Even before building or selecting, footer & inline actions stay hidden
                Assert.False(vm.CanViewSelectedResult);
                Assert.False(vm.Files[0].ShowResultActions);

                // Selecting a pending ("Sẵn sàng") item must NOT reveal the 3D result actions
                vm.SelectedItem = vm.Files[0];
                Assert.True(vm.Files[0].IsSelected);
                Assert.False(vm.Files[0].ShowResultActions);
                Assert.False(vm.CanViewSelectedResult);

                vm.AutoOpenResult = false;
                await vm.StartBuildAsync();

                // After batch build finishes, SelectedItem is reset to null so user must left-click explicitly;
                // Footer card stays collapsed in Batch mode
                Assert.True(vm.IsBuildFinished);
                Assert.True(vm.BuildSucceeded);
                Assert.Null(vm.SelectedItem);
                Assert.False(vm.CanViewSelectedResult);
                Assert.False(vm.Files[0].IsSelected);
                Assert.False(vm.Files[0].ShowResultActions);

                // Left-clicking the completed card reveals the inline vertical action list beside it (still not footer)
                vm.SelectedItem = vm.Files[0];
                Assert.True(vm.Files[0].IsSelected);
                Assert.True(vm.Files[0].ShowResultActions);
                Assert.False(vm.CanViewSelectedResult);

                // Selecting/marking an errored item hides the inline actions again
                vm.Files[0].Status = "Lỗi: kiểm tra";
                Assert.False(vm.Files[0].ShowResultActions);

                // Switching to Active Drawing mode shows footer result card when build succeeded
                vm.IsActiveDrawingMode = true;
                Assert.True(vm.CanViewSelectedResult);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [Fact]
        public void BuildStudioView_ComboBoxes_Display_FriendlyText_And_Inputs_HaveRoundedBorders()
        {
            Exception? threadEx = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var host = new FakeBuildStudioHost { HasActiveModel = false };
                    var vm = new BuildStudioViewModel(host);
                    var view = new BuildStudioView(vm);
                    view.Measure(new System.Windows.Size(880, 760));
                    view.Arrange(new System.Windows.Rect(0, 0, 880, 760));
                    view.UpdateLayout();

                    var combos = new List<System.Windows.Controls.ComboBox>();
                    var textBoxes = new List<System.Windows.Controls.TextBox>();
                    void Walk(System.Windows.DependencyObject d)
                    {
                        if (d is System.Windows.Controls.ComboBox c) combos.Add(c);
                        if (d is System.Windows.Controls.TextBox tb && !tb.IsReadOnly) textBoxes.Add(tb);
                        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
                        for (int i = 0; i < count; i++) Walk(System.Windows.Media.VisualTreeHelper.GetChild(d, i));
                    }
                    Walk(view);

                    Assert.Equal(2, combos.Count);
                    var renderedTexts = new List<string>();
                    foreach (var cbo in combos)
                    {
                        cbo.ApplyTemplate();
                        cbo.Measure(new System.Windows.Size(400, 32));
                        cbo.Arrange(new System.Windows.Rect(0, 0, 400, 32));
                        cbo.UpdateLayout();

                        var cp = cbo.Template?.FindName("ContentSite", cbo) as System.Windows.Controls.ContentPresenter;
                        Assert.NotNull(cp);
                        Assert.True(System.Windows.Media.VisualTreeHelper.GetChildrenCount(cp!) > 0);
                        var tb = System.Windows.Media.VisualTreeHelper.GetChild(cp!, 0) as System.Windows.Controls.TextBlock;
                        Assert.NotNull(tb);
                        Assert.False(string.IsNullOrWhiteSpace(tb!.Text));
                        Assert.DoesNotContain("PipingAgent.UI.", tb.Text);
                        renderedTexts.Add(tb.Text);
                    }

                    Assert.Contains(renderedTexts, t => t.Contains("Tự động nhận diện từ BOM"));
                    Assert.Contains(renderedTexts, t => t.Contains("Gom theo Tuyến"));

                    Assert.True(textBoxes.Count >= 2);
                    foreach (var tb in textBoxes)
                    {
                        tb.ApplyTemplate();
                        var bd = tb.Template?.FindName("bd", tb) as System.Windows.Controls.Border;
                        Assert.NotNull(bd);
                        Assert.Equal(new System.Windows.CornerRadius(6), bd!.CornerRadius);
                    }
                }
                catch (Exception ex)
                {
                    threadEx = ex;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (threadEx != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(threadEx).Throw();
            }
        }
    }
}
