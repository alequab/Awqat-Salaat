using AwqatSalaat.Configurations;
using CsvHelper;
using CsvHelper.Configuration;
using Serilog;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AwqatSalaat.Services.CSV
{
    internal class CsvClient : IServiceClient
    {
        public bool SupportMonthlyData => true;

        public Task<ServiceData> GetDataAsync(IRequest request)
        {
            var req = (CsvRequest)request;
            Log.Debug("[CSV] Getting data for request: {@request}", req);

            try
            {
                using (var reader = new StreamReader(req.FilePath))
                {
                    var config = new CsvConfiguration(CultureInfo.InvariantCulture)
                    {
                        HasHeaderRecord = req.HasHeader
                    };
                    using (var csv = new CsvReader(reader, config))
                    {
                        csv.Context.RegisterClassMap(new CsvTimesMap(req.ColumnsMap));

                        var dict = new Dictionary<DateTime, Data.PrayerTimes>();

                        if (req.HasDateColumn)
                        {
                            int counter = 0;

                            while (csv.Read())
                            {
                                if (counter > 366)
                                {
                                    throw new InvalidOperationException("CSV file contains more rows than expected");
                                }

                                var record = csv.GetRecord<CsvTimes>();
                                var date = DateTime.MinValue;

                                try
                                {
                                    if (string.IsNullOrEmpty(record.Date))
                                    {
                                        // No year in the file: use the requested one (e.g. 1 January asked on 31 December)
                                        date = new DateTime(req.Date.Year, int.Parse(record.Month, CultureInfo.InvariantCulture), int.Parse(record.Day, CultureInfo.InvariantCulture));
                                    }
                                    else
                                    {
                                        date = ParseDate(record.Date, req.Date.Year);
                                    }
                                }
                                catch
                                {
                                    continue;
                                }
                                finally
                                {
                                    counter++;
                                }

                                if (req.Date.Year == date.Year && req.Date.Month == date.Month)
                                {
                                    if (req.GetEntireMonth || req.Date.Day == date.Day)
                                    {
                                        dict.Add(date, GetPrayerTimes(record, date));

                                        if (!req.GetEntireMonth)
                                        {
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        else
                        {
                            var dates = req.Range == CsvImportRange.Year ? GetYearDates(req.Date.Year) : GetMonthDates(req.Date.Year, req.Date.Month);

                            foreach (var date in dates)
                            {
                                if (date.Month > req.Date.Month || !csv.Read())
                                {
                                    break;
                                }

                                var record = csv.GetRecord<CsvTimes>();

                                if (req.Date.Month == date.Month)
                                {
                                    if (req.GetEntireMonth || req.Date.Day == date.Day)
                                    {
                                        dict.Add(date, GetPrayerTimes(record, date));

                                        if (!req.GetEntireMonth)
                                        {
                                            break;
                                        }
                                    }
                                }
                            }
                        }

                        return Task.FromResult(new ServiceData { Times = dict });
                    }
                }
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        private static Data.PrayerTimes GetPrayerTimes(CsvTimes csvTimes, DateTime date)
        {
            var dayTimes = new Dictionary<string, DateTime>
            {
                [nameof(Data.PrayerTimes.Fajr)] = ParseTimeToLocal(csvTimes.Fajr, date),
                [nameof(Data.PrayerTimes.Shuruq)] = ParseTimeToLocal(csvTimes.Shuruq, date),
                [nameof(Data.PrayerTimes.Dhuhr)] = ParseTimeToLocal(csvTimes.Dhuhr, date),
                [nameof(Data.PrayerTimes.Asr)] = ParseTimeToLocal(csvTimes.Asr, date),
                [nameof(Data.PrayerTimes.Maghrib)] = ParseTimeToLocal(csvTimes.Maghrib, date),
                [nameof(Data.PrayerTimes.Isha)] = ParseTimeToLocal(csvTimes.Isha, date),
            };

            Data.PrayerTimes.MoveIshaAfterMidnight(dayTimes);
            return new Data.PrayerTimes(dayTimes);
        }

        // The date is written in the format of the PC. Some PCs don't use the Gregorian calendar (e.g. Hijri in Saudi Arabia),
        // and the file may follow either of them, so the Gregorian calendar is tried when the PC's one gives another year.
        private static DateTime ParseDate(string text, int expectedYear)
        {
            var culture = CultureInfo.CurrentCulture;

            if (culture.DateTimeFormat.Calendar is GregorianCalendar)
            {
                return DateTime.Parse(text, culture);
            }

            if (DateTime.TryParse(text, culture, DateTimeStyles.None, out var date) && Math.Abs(date.Year - expectedYear) <= 1)
            {
                return date;
            }

            culture = (CultureInfo)culture.Clone();
            culture.DateTimeFormat.Calendar = culture.OptionalCalendars.OfType<GregorianCalendar>().First();

            return DateTime.Parse(text, culture);
        }

        private static DateTime ParseTimeToLocal(string time, DateTime baseDate)
        {
            var dt = baseDate + DateTime.Parse(time, CultureInfo.InvariantCulture).TimeOfDay;

            return TimeZoneInfo.ConvertTime(dt, TimeZoneInfo.Local);
        }

        // A year file is used for the requested year, so it keeps working after 31 December
        private static IEnumerable<DateTime> GetYearDates(int year)
        {
            var date = new DateTime(year, 1, 1);

            while (date.Year == year)
            {
                yield return date;
                date = date.AddDays(1);
            }
        }

        // Same for a month file: it is used for the requested month
        private static IEnumerable<DateTime> GetMonthDates(int year, int month)
        {
            var date = new DateTime(year, month, 1);

            while (date.Month == month)
            {
                yield return date;
                date = date.AddDays(1);
            }
        }
    }
}
