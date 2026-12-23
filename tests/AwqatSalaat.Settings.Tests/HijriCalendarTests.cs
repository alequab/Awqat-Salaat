using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AwqatSalaat.Data;
using AwqatSalaat.Services;
using AwqatSalaat.ViewModels;
using Xunit;

namespace AwqatSalaat.Settings.Tests
{
    // The calendar must show every day of the chosen Hijri month, whatever months the service gives
    public sealed class HijriCalendarTests : IDisposable
    {
        private readonly Properties.Settings settings = Properties.Settings.Default;

        public HijriCalendarTests()
        {
            settings.Reset();
            settings.Service = PrayerTimesService.AlAdhan;
        }

        public void Dispose() => settings.Reset();

        [Theory]
        // Services with Gregorian months only, for all the months of ten years
        [InlineData(CalendarType.UmAlQura, 0, false)]
        [InlineData(CalendarType.Hijri, 0, false)]
        // Services with Hijri months (Umm Al-Qura), while the user's calendar differs by a few days
        [InlineData(CalendarType.Hijri, 0, true)]
        [InlineData(CalendarType.Hijri, 2, true)]
        [InlineData(CalendarType.Hijri, -2, true)]
        public async Task EveryDayOfTheMonth_IsAvailable(CalendarType type, int adjustment, bool serviceHasHijriMonths)
        {
            settings.CalendarType = type;
            settings.HijriAdjustment = adjustment;
            var vm = new CalendarViewModel { UseHijriCalendar = true, UseGregorianCalendar = false };
            var calendar = vm.GetHijriCalendar();
            var client = new MonthClient(serviceHasHijriMonths);
            var failures = new List<string>();

            for (int year = 1445; year < 1455; year++)
            {
                for (int month = 1; month <= 12; month++)
                {
                    vm.HijriYear = year;
                    vm.HijriMonth = month;
                    var first = calendar.ToDateTime(year, month, 1, 0, 0, 0, 0);
                    var data = client.Month(first, year, month);

                    await vm.AddMissingDays(client, data, first, calendar);

                    var missing = Enumerable.Range(0, calendar.GetDaysInMonth(year, month)).Select(i => first.AddDays(i)).Where(d => !data.ContainsKey(d)).ToList();

                    if (missing.Count > 0)
                    {
                        failures.Add($"{year}/{month}: {string.Join(", ", missing.Select(d => d.ToString("yyyy-MM-dd")))}");
                    }
                }
            }

            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }

        private sealed class MonthClient : IServiceClient
        {
            private static readonly Calendar UmAlQura = new UmAlQuraCalendar();
            private readonly bool hijri;

            public MonthClient(bool hijri) => this.hijri = hijri;

            public bool SupportMonthlyData => true;

            public Task<ServiceData> GetDataAsync(IRequest request)
            {
                var r = (RequestBase)request;
                return Task.FromResult(new ServiceData { Times = Month(r.Date, r.HijriYear, r.HijriMonth) });
            }

            public Dictionary<DateTime, PrayerTimes> Month(DateTime date, int hijriYear, int hijriMonth)
            {
                var first = hijri ? UmAlQura.ToDateTime(hijriYear, hijriMonth, 1, 0, 0, 0, 0) : new DateTime(date.Year, date.Month, 1);
                int days = hijri ? UmAlQura.GetDaysInMonth(hijriYear, hijriMonth) : DateTime.DaysInMonth(date.Year, date.Month);
                return Enumerable.Range(0, days).ToDictionary(i => first.AddDays(i), _ => new PrayerTimes(new Dictionary<string, DateTime>()));
            }
        }
    }
}
