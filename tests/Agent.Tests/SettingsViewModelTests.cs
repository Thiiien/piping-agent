using System;
using System.Collections.Generic;
using System.IO;
using PipingAgent.Hosting;
using PipingAgent.UI;
using Xunit;

namespace Agent.Tests
{
    [CollectionDefinition("UiLanguage", DisableParallelization = true)]
    public class UiLanguageCollection { }

    [Collection("UiLanguage")]
    public class SettingsViewModelTests
    {
        private sealed class FakeSettingsHost : ISettingsHost
        {
            public SystemSettingsDto Stored { get; set; } = new SystemSettingsDto
            {
                Language = "vi",
                DefaultOutputDirectory = "C:\\OutDefault",
                DefaultPipeStandard = "AUTO",
                DefaultDn = 25,
                AutoOpenResult = true,
                ShowPortMarkers = false,
                ReadBomAndCutList = true,
                MatchContinuations = true,
                DefaultProfilePath = "C:\\Profiles\\default.json"
            };

            public bool AgentConfigOpened { get; private set; }
            public bool LogsFolderOpened { get; private set; }
            public bool SaveCalled { get; private set; }

            public SystemSettingsDto LoadSettings() => Stored;

            public void SaveSettings(SystemSettingsDto settings)
            {
                SaveCalled = true;
                Stored = settings;
            }

            public IReadOnlyList<ProfileOption> GetAvailableProfiles() => new[]
            {
                new ProfileOption { Path = "C:\\Profiles\\default.json", DisplayName = "default" },
                new ProfileOption { Path = "C:\\Profiles\\isogen.json", DisplayName = "isogen" }
            };

            public string? PickFolder(string? initialFolder) => "D:\\CustomOut";
            public void OpenAgentConfig() => AgentConfigOpened = true;
            public void OpenLogsFolder() => LogsFolderOpened = true;
        }

        [Fact]
        public void AppSettings_MergesLastProfileAndLanguageWithoutOverwriting()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "PA_SettingsTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var path = Path.Combine(tempDir, "settings.json");

            try
            {
                AppSettings.Save(new AppSettings
                {
                    Language = "en",
                    DefaultDn = 40,
                    DefaultPipeStandard = "ASTM-A269",
                    DefaultOutputDirectory = "D:\\Iso3D",
                    ShowPortMarkers = true
                }, path);

                // RememberProfile must preserve language & build defaults
                AppSettings.UpdateLastProfile("C:\\Profiles\\custom.json", path);
                var afterProfile = AppSettings.Load(path);
                Assert.Equal("en", afterProfile.Language);
                Assert.Equal(40, afterProfile.DefaultDn);
                Assert.Equal("ASTM-A269", afterProfile.DefaultPipeStandard);
                Assert.Equal("D:\\Iso3D", afterProfile.DefaultOutputDirectory);
                Assert.True(afterProfile.ShowPortMarkers);
                Assert.Equal("C:\\Profiles\\custom.json", afterProfile.LastProfile);

                // UpdateLanguage must preserve lastProfile & defaults
                AppSettings.UpdateLanguage("vi", path);
                var afterLang = AppSettings.Load(path);
                Assert.Equal("vi", afterLang.Language);
                Assert.Equal("C:\\Profiles\\custom.json", afterLang.LastProfile);
                Assert.Equal(40, afterLang.DefaultDn);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void SettingsViewModel_SaveAndSwitchLanguage_UpdatesUiTextAndStatuses()
        {
            var prev = UiText.CurrentLanguage;
            try
            {
                UiText.SetLanguage("vi");
                var host = new FakeSettingsHost();
                var vm = new SettingsViewModel(host);

                vm.Language = "en";
                vm.DefaultDn = 50;
                vm.DefaultPipeStandard = "ASME-B36.10";
                vm.ShowPortMarkers = true;
                vm.BrowseOutputFolder();
                Assert.Equal("D:\\CustomOut", vm.DefaultOutputDirectory);

                vm.Save();
                Assert.True(host.SaveCalled);
                Assert.Equal("en", host.Stored.Language);
                Assert.Equal(50, host.Stored.DefaultDn);
                Assert.Equal(UiLanguage.En, UiText.CurrentLanguage);

                var item = new BatchFileItem { Status = "Hoàn tất" };
                Assert.Equal("✓ Completed", item.StatusDisplay);

                vm.ResetToDefaults();
                Assert.Equal("vi", vm.Language);
                Assert.Equal(25, vm.DefaultDn);

                vm.OpenAgentConfig();
                vm.OpenLogsFolder();
                Assert.True(host.AgentConfigOpened);
                Assert.True(host.LogsFolderOpened);
            }
            finally
            {
                UiText.SetLanguage(prev);
            }
        }

        [Fact]
        public void SettingsView_RendersCleanlyInBothLanguagesWithRoundedInputs()
        {
            Exception? threadEx = null;
            var prev = UiText.CurrentLanguage;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    foreach (var lang in new[] { "vi", "en" })
                    {
                        UiText.SetLanguage(lang);
                        var host = new FakeSettingsHost();
                        host.Stored.Language = lang;
                        var vm = new SettingsViewModel(host);
                        var view = new SettingsView(vm);
                        view.Measure(new System.Windows.Size(640, 620));
                        view.Arrange(new System.Windows.Rect(0, 0, 640, 620));
                        view.UpdateLayout();

                        var combos = new List<System.Windows.Controls.ComboBox>();
                        void Walk(System.Windows.DependencyObject d)
                        {
                            if (d is System.Windows.Controls.ComboBox c) combos.Add(c);
                            var n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
                            for (int i = 0; i < n; i++) Walk(System.Windows.Media.VisualTreeHelper.GetChild(d, i));
                        }
                        Walk(view);
                        Assert.Equal(3, combos.Count);

                        foreach (var cbo in combos)
                        {
                            cbo.ApplyTemplate();
                            cbo.Measure(new System.Windows.Size(300, 32));
                            cbo.Arrange(new System.Windows.Rect(0, 0, 300, 32));
                            cbo.UpdateLayout();
                            var cp = cbo.Template?.FindName("ContentSite", cbo) as System.Windows.Controls.ContentPresenter;
                            Assert.NotNull(cp);
                            Assert.True(System.Windows.Media.VisualTreeHelper.GetChildrenCount(cp!) > 0);
                            var tb = System.Windows.Media.VisualTreeHelper.GetChild(cp!, 0) as System.Windows.Controls.TextBlock;
                            Assert.NotNull(tb);
                            Assert.False(string.IsNullOrWhiteSpace(tb!.Text));
                            Assert.DoesNotContain("PipingAgent.UI.", tb.Text);
                        }
                    }
                }
                catch (Exception ex)
                {
                    threadEx = ex;
                }
                finally
                {
                    UiText.SetLanguage(prev);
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
