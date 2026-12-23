using AwqatSalaat.Data;
using AwqatSalaat.Helpers;
using AwqatSalaat.Services;
using AwqatSalaat.Services.AlAdhan;
using AwqatSalaat.Services.SalahHour;
using AwqatSalaat.Services.Local;
using AwqatSalaat.Services.CSV;
using AwqatSalaat.Services.Diyanet;
using AwqatSalaat.Services.WaktuSolat;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Serilog;

namespace AwqatSalaat.ViewModels
{
    public class CalendarViewModel : ObservableObject
    {
        private int gregorianYear;
        private int gregorianMonth;
        private int hijriYear;
        private int hijriMonth;
        private bool useGregorianCalendar = true;
        private bool useHijriCalendar;
        private bool isBusy;

        public int GregorianYear { get => gregorianYear; set => SetProperty(ref gregorianYear, value); }
        public int GregorianMonth { get => gregorianMonth; set => SetProperty(ref gregorianMonth, value); }
        public int HijriYear { get => hijriYear; set => SetProperty(ref hijriYear, value); }
        public int HijriMonth { get => hijriMonth; set => SetProperty(ref hijriMonth, value); }
        public bool UseGregorianCalendar { get => useGregorianCalendar; set => SetProperty(ref useGregorianCalendar, value); }
        public bool UseHijriCalendar { get => useHijriCalendar; set => SetProperty(ref useHijriCalendar, value); }
        public bool IsBusy { get => isBusy; set => SetProperty(ref isBusy, value); }
        public CalendarResult Result { get; } = new CalendarResult();
        public ICommand Refresh { get; }

        private Properties.Settings Settings => Properties.Settings.Default;

        public CalendarViewModel()
        {
            Refresh = new RelayCommand(RefreshExecute);

            var currentDate = TimeStamp.Date;
            gregorianYear = currentDate.Year;
            gregorianMonth = currentDate.Month;
            var cal = GetHijriCalendar();
            hijriYear = cal.GetYear(currentDate);
            hijriMonth = cal.GetMonth(currentDate);
        }

        private async void RefreshExecute(object obj)
        {
            try
            {
                Log.Information("Start refreshing calendar");
                IsBusy = true;

                Result.PopulateData(null, false, null, null);

                IServiceClient serviceClient = GetServiceClient(Settings.Service);
                DateTime dateTime;
                Calendar calendar = GetHijriCalendar();

                if (useGregorianCalendar)
                {
                    dateTime = new DateTime(gregorianYear, gregorianMonth, 1);
                }
                else
                {
                    dateTime = calendar.ToDateTime(hijriYear, hijriMonth, 1, 0, 0, 0, 0, calendar.Eras[0]);
                }

                var request = BuildRequest(dateTime);

                var result = await serviceClient.GetDataAsync(request);
                var times = result?.Times;

                if (UseHijriCalendar && times?.Count > 0)
                {
                    await AddMissingDays(serviceClient, times, dateTime, calendar);
                    times = FilterHijriRecords(times, HijriMonth, calendar);
                }

                Result.PopulateData(times, UseHijriCalendar, calendar, GetLocation(result?.Location));
            }
            catch (Exception ex)
            {
#if DEBUG
                throw;
#endif
            }
            finally
            {
                IsBusy = false;
            }
        }

        // A service that only knows Gregorian months, or whose Hijri dates differ from the selected calendar,
        // may leave out the first or last days of the month: they are in the previous or next month of the service
        internal async Task AddMissingDays(IServiceClient serviceClient, Dictionary<DateTime, PrayerTimes> data, DateTime firstDay, Calendar calendar)
        {
            var lastDay = firstDay.AddDays(calendar.GetDaysInMonth(HijriYear, HijriMonth) - 1);

            if (data.Keys.Min() > firstDay)
            {
                Log.Debug("Adding missing days from the previous month");
                await AddMonth(-1);
            }

            // A Hijri month that starts on 31 January ends in March
            for (int offset = 1; offset <= 2 && data.Keys.Max() < lastDay; offset++)
            {
                Log.Debug("Adding missing days from the next month");
                await AddMonth(offset);
            }

            async Task AddMonth(int offset)
            {
                var gregorianMonth = new DateTime(firstDay.Year, firstDay.Month, 1).AddMonths(offset);
                var month = HijriMonth + offset;
                var yearOffset = month < 1 ? -1 : month > 12 ? 1 : 0;
                var request = BuildRequest(gregorianMonth, offset - yearOffset * 12, yearOffset);
                var result = await serviceClient.GetDataAsync(request);

                foreach (var time in result.Times.Where(kv => kv.Key >= firstDay && kv.Key <= lastDay && !data.ContainsKey(kv.Key)))
                {
                    data.Add(time.Key, time.Value);
                }
            }
        }

        private Dictionary<DateTime, PrayerTimes> FilterHijriRecords(Dictionary<DateTime, PrayerTimes> data, int month, Calendar calendar)
        {
            return data.Where(kv => calendar.GetMonth(kv.Key) == month).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        private IServiceClient GetServiceClient(PrayerTimesService service)
        {
            Log.Debug($"[Calendar] Creating client for service: {service}");

            switch (service)
            {
                case PrayerTimesService.SalahHour:
                    return new SalahHourClient();
                case PrayerTimesService.AlAdhan:
                    return new AlAdhanClient();
                case PrayerTimesService.Local:
                    return new LocalClient();
                case PrayerTimesService.CSV:
                    return new CsvClient();
                case PrayerTimesService.WaktuSolat:
                    return new WaktuSolatClient();
                case PrayerTimesService.Diyanet:
                    return new DiyanetClient();
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private IRequest BuildRequest(DateTime date, int hijriMonthOffset = 0, int hijriYearOffset = 0)
        {
            Log.Debug($"[Calendar] Building request for service: {Settings.Service}");
            RequestBase request;

            switch (Settings.Service)
            {
                case PrayerTimesService.SalahHour:
                    request = new SalahHourRequest
                    {
                        CountryCode = Settings.CountryCode,
                        ZipCode = Settings.ZipCode,
                        TimeZone = Settings.LocationDetection != LocationDetectionMode.ByCountryCode ? TimeZoneHelper.GetIanaTimeZone() : null,
                    };
                    break;
                case PrayerTimesService.AlAdhan:
                    request = new AlAdhanRequest
                    {
                        Country = Settings.CountryCode,
                        City = Settings.City,
                    };
                    break;
                case PrayerTimesService.Local:
                    request = new LocalRequest()
                    {
                        HijriCalendar = GetHijriCalendar()
                    };
                    break;
                case PrayerTimesService.CSV:
                    request = BuildCsvRequest();
                    break;
                case PrayerTimesService.WaktuSolat:
                    request = new WaktuSolatRequest();
                    break;
                case PrayerTimesService.Diyanet:
                    request = new DiyanetRequest
                    {
                        DistrictId = Settings.DiyanetDistrict,
                        CountryName = Settings.DiyanetCountryName,
                        DistrictName = Settings.DiyanetDistrictName,
                    };
                    break;
                default:
                    return null;
            }

            request.Date = date;
            request.GetEntireMonth = true;
            request.UseHijri = UseHijriCalendar;
            request.HijriYear = HijriYear + hijriYearOffset;
            request.HijriMonth = HijriMonth + hijriMonthOffset;
            request.Method = Settings.CalculationMethod;
            request.JuristicSchool = Settings.School;
            request.HighLatitudeMethod = Settings.HighLatitudeMethod;

            if (Settings.LocationDetection != LocationDetectionMode.ByCountryCode)
            {
                request.Latitude = Settings.Latitude;
                request.Longitude = Settings.Longitude;
                request.UseCoordinates = true;
            }

            Log.Debug("[Calendar] Request built: {@request}", request);
            return request;
        }

        private CsvRequest BuildCsvRequest()
        {
            var map = new Dictionary<string, int>
            {
                [nameof(CsvTimes.Fajr)] = Settings.CSV_Map_Fajr,
                [nameof(CsvTimes.Shuruq)] = Settings.CSV_Map_Shuruq,
                [nameof(CsvTimes.Dhuhr)] = Settings.CSV_Map_Dhuhr,
                [nameof(CsvTimes.Asr)] = Settings.CSV_Map_Asr,
                [nameof(CsvTimes.Maghrib)] = Settings.CSV_Map_Maghrib,
                [nameof(CsvTimes.Isha)] = Settings.CSV_Map_Isha,
            };

            if (Settings.CSV_HasDateColumn)
            {
                if (Settings.CSV_DateColumnSchema == Configurations.CsvImportDateColumnSchema.Single)
                {
                    map.Add(nameof(CsvTimes.Date), Settings.CSV_Map_Date);
                }
                else
                {
                    map.Add(nameof(CsvTimes.Day), Settings.CSV_Map_Day);
                    map.Add(nameof(CsvTimes.Month), Settings.CSV_Map_Month);
                }
            }

            return new CsvRequest
            {
                FilePath = Settings.CSV_FilePath,
                HasHeader = Settings.CSV_HasHeader,
                HasDateColumn = Settings.CSV_HasDateColumn,
                Range = Settings.CSV_Range,
                ColumnsMap = map,
            };
        }

        private string GetLocation(Location responseLocation)
        {
            string country = null;
            string city = null;

            if (Settings.Service == PrayerTimesService.SalahHour
                || Settings.Service == PrayerTimesService.QCH
                || Settings.Service == PrayerTimesService.WaktuSolat
                || Settings.Service == PrayerTimesService.Diyanet)
            {
                country = responseLocation?.Country;
                city = responseLocation?.City;
            }

            if (string.IsNullOrEmpty(country) && Settings.CountryCode is string countryCode)
            {
                country = CountriesProvider.GetCountries().FirstOrDefault(c => c.Code == countryCode)?.Name;
            }

            if (string.IsNullOrEmpty(city))
            {
                city = Settings.City;
            }

            return $"{city}, {country}";
        }

        public Calendar GetHijriCalendar()
        {
            if (Settings.CalendarType == CalendarType.UmAlQura)
            {
                return Calendar.ReadOnly(new UmAlQuraCalendar());
            }
            else
            {
                HijriCalendar hijriCalendar = new HijriCalendar();
                hijriCalendar.HijriAdjustment = Settings.HijriAdjustment;
                return Calendar.ReadOnly(hijriCalendar);
            }
        }
    }

    public class CalendarRecord
    {
        public DateTime Date { get; }
        public PrayerTimes Times { get; }

        public CalendarRecord(DateTime date, PrayerTimes times)
        {
            Date = date;
            Times = times;
        }
    }

    public class CalendarResult : ObservableObject
    {
        private string location;
        private bool isHijriMonth;
        private DateTime? firstDate, lastDate;

        public string Location { get => location; private set => SetProperty(ref location, value); }
        public bool IsHijriMonth { get => isHijriMonth; private set => SetProperty(ref isHijriMonth, value); }
        public DateTime? FirstDate { get => firstDate; private set => SetProperty(ref firstDate, value); }
        public DateTime? LastDate { get => lastDate; private set => SetProperty(ref lastDate, value); }
        public Calendar HijriCalendar { get; private set; }
        public ObservableCollection<CalendarRecord> PrayerTimes { get; } = new ObservableCollection<CalendarRecord>();
        public bool HasData => PrayerTimes?.Count > 0;

        internal void PopulateData(Dictionary<DateTime, PrayerTimes> data, bool isHijri, Calendar hijriCalendar, string location)
        {
            if (HasData)
            {
                PrayerTimes.Clear();
                FirstDate = null;
                LastDate = null;
                location = null;
            }

            if (data?.Count > 0)
            {
                foreach (var time in data.OrderBy(kv => kv.Key))
                {
                    var record = new CalendarRecord(time.Key, time.Value);
                    PrayerTimes.Add(record);
                }

                IsHijriMonth = isHijri;
                HijriCalendar = hijriCalendar;
                FirstDate = PrayerTimes[0].Date;
                LastDate = PrayerTimes[PrayerTimes.Count - 1].Date;
                Location = location;
            }

            OnPropertyChanged(nameof(HasData));
        }
    }
}
