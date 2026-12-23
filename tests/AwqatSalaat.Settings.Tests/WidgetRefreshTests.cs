using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AwqatSalaat.Data;
using AwqatSalaat.Helpers;
using AwqatSalaat.Services;
using AwqatSalaat.ViewModels;
using Xunit;

namespace AwqatSalaat.Settings.Tests
{
    // What the widget shows when a refresh fails, brings no usable data, or overlaps with saving the settings
    public sealed class WidgetRefreshTests : IDisposable
    {
        private static readonly DateTime Day = new DateTime(2026, 1, 15);

        private readonly Properties.Settings settings = Properties.Settings.Default;
        private DateTime now = Day.AddHours(13);

        public WidgetRefreshTests()
        {
            settings.Reset();
            settings.IsConfigured = true;
            settings.EnableLogs = false;
            settings.Service = PrayerTimesService.Local;
            settings.MethodString = "MWL";
            settings.LocationDetection = LocationDetectionMode.ByCoordinates;
            settings.Latitude = 30m;
            settings.Longitude = (decimal)(TimeZoneInfo.Local.GetUtcOffset(Day).TotalHours * 15);
            TimeStamp.SetClockForTests(() => now);
        }

        public void Dispose()
        {
            TimeStamp.SetClockForTests(null);
            settings.Reset();
        }

        [Fact]
        public void Timeout_KeepsTheLoadedTimes()
        {
            var vm = new WidgetViewModel();
            var shown = vm.DisplayedTime.Key;
            // HttpClient reports a timeout as TaskCanceledException
            UseClient(vm, _ => Task.FromException<ServiceData>(new TaskCanceledException()));

            vm.Refresh.Execute(null);

            Assert.False(vm.HasError, vm.ErrorMessage);
            Assert.Equal(shown, vm.DisplayedTime?.Key);
        }

        [Fact]
        public void DataWithoutTheShownDay_IsAnError()
        {
            var vm = new WidgetViewModel();
            UseClient(vm, _ => Task.FromResult(new ServiceData { Times = new Dictionary<DateTime, PrayerTimes>() }));

            vm.Refresh.Execute(null);

            Assert.True(vm.HasError);
        }

        [Fact]
        public void ServiceSettingsSavedDuringRefresh_NewSettingsWin()
        {
            var vm = new WidgetViewModel();
            var pending = new TaskCompletionSource<ServiceData>();
            UseClient(vm, _ => pending.Task);
            vm.Refresh.Execute(null);

            vm.WidgetSettings.Realtime.Latitude = 45m;
            vm.WidgetSettings.Save.Execute(null);
            var wrong = new PrayerTimes(vm.Items.ToDictionary(i => i.Key, i => i.Time.AddMinutes(-7)));
            pending.SetResult(new ServiceData { Times = new Dictionary<DateTime, PrayerTimes> { [Day] = wrong } });

            var expected = new WidgetViewModel();
            Assert.False(vm.IsRefreshing);
            Assert.Equal(expected.Items.Select(i => i.Time), vm.Items.Select(i => i.Time));
        }

        [Fact]
        public void AdjustmentThatMovesAPrayerAfterNow_MakesItNextAgain()
        {
            var vm = new WidgetViewModel();
            var dhuhr = vm.Items.Single(i => i.Key == nameof(PrayerTimes.Dhuhr));
            now = dhuhr.Time.AddMinutes(20);
            vm.Refresh.Execute(null);
            Assert.Equal(nameof(PrayerTimes.Asr), vm.Next.Key);

            vm.WidgetSettings.Realtime.GetPrayerConfig(nameof(PrayerTimes.Dhuhr)).Adjustment = 30;
            vm.WidgetSettings.Save.Execute(null);

            Assert.Equal(nameof(PrayerTimes.Dhuhr), vm.Next.Key);
            Assert.Equal(nameof(PrayerTimes.Dhuhr), vm.DisplayedTime.Key);
        }

        [Fact]
        public void HidingShuruq_WhileItIsShown_ShowsDhuhr()
        {
            var vm = new WidgetViewModel();
            now = vm.Items.Single(i => i.Key == nameof(PrayerTimes.Shuruq)).Time.AddMinutes(-20);
            vm.Refresh.Execute(null);
            Assert.Equal(nameof(PrayerTimes.Shuruq), vm.DisplayedTime.Key);

            vm.WidgetSettings.Realtime.GetPrayerConfig(nameof(PrayerTimes.Shuruq)).IsVisible = false;
            vm.WidgetSettings.Save.Execute(null);

            Assert.Equal(nameof(PrayerTimes.Dhuhr), vm.DisplayedTime.Key);
        }

        [Fact]
        public void Reminder_StartsAndStopsOnce_AndStopsWhenAnotherPrayerBecomesNext()
        {
            settings.NotificationDistance = 10;
            var vm = new WidgetViewModel();
            var asr = vm.Items.Single(i => i.Key == nameof(PrayerTimes.Asr));
            int started = 0, stopped = 0;
            vm.NearNotificationStarted += () => started++;
            vm.NearNotificationStopped += () => stopped++;

            now = asr.Time.AddMinutes(-5);
            TimeStamp.TickForTests();
            Assert.Equal((1, 0), (started, stopped));

            // Asr is moved out of the reminder period
            vm.WidgetSettings.Realtime.GetPrayerConfig(nameof(PrayerTimes.Asr)).Adjustment = 30;
            vm.WidgetSettings.Save.Execute(null);
            Assert.Equal((1, 1), (started, stopped));

            now = asr.Time.AddMinutes(-5);
            TimeStamp.TickForTests();
            now = asr.Time.AddSeconds(1);
            TimeStamp.TickForTests();
            Assert.Equal((2, 2), (started, stopped));
        }

        private static void UseClient(WidgetViewModel vm, Func<IRequest, Task<ServiceData>> getData)
            => typeof(WidgetViewModel).GetField("serviceClient", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(vm, new FakeClient { GetData = getData });

        private sealed class FakeClient : IServiceClient
        {
            public Func<IRequest, Task<ServiceData>> GetData;
            public bool SupportMonthlyData => true;
            public Task<ServiceData> GetDataAsync(IRequest request) => GetData(request);
        }
    }
}
