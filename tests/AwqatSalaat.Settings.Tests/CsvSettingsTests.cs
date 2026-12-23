using System;
using System.IO;
using AwqatSalaat.Configurations;
using AwqatSalaat.Data;
using AwqatSalaat.ViewModels;
using Xunit;

namespace AwqatSalaat.Settings.Tests
{
    public sealed class CsvSettingsTests : IDisposable
    {
        private readonly string file = Path.GetTempFileName();

        public CsvSettingsTests() => Properties.Settings.Default.Reset();

        public void Dispose()
        {
            Properties.Settings.Default.Reset();
            File.Delete(file);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Save_WithoutATimeColumn_IsRejected(bool hasDateColumn)
        {
            var vm = new WidgetSettingsViewModel();
            string rejected = null;
            vm.SaveRejected += e => rejected = e;
            var s = vm.Realtime;
            s.Service = PrayerTimesService.CSV;
            s.City = "Somewhere";
            s.CSV_FilePath = file;
            s.CSV_HasDateColumn = hasDateColumn;
            s.CSV_DateColumnSchema = CsvImportDateColumnSchema.Single;
            s.CSV_Map_Date = 0;
            s.CSV_Map_Fajr = -1;

            vm.Save.Execute(null);

            Assert.Equal("MissingCsvTimeColumn", rejected);
            vm.Cancel.Execute(null);
        }

        [Fact]
        public void LoadingAFile_KeepsTheColumnsItHas_AndUpdatesTheirBoxes()
        {
            File.WriteAllText(file, "Fajr,Shuruq\n05:00,06:30");
            var vm = new WidgetSettingsViewModel();
            var s = vm.Realtime;
            s.CSV_FilePath = file;
            s.CSV_HasHeader = true;
            s.CSV_Map_Fajr = 0;
            s.CSV_Map_Shuruq = 1;
            s.CSV_Map_Dhuhr = 7; // from another file
            int notified = 0;
            s.PropertyChanged += (_, e) => notified += e.PropertyName == nameof(s.CSV_Map_Shuruq) ? 1 : 0;

            vm.CsvImporter.Load.Execute(null);

            Assert.True(notified > 0);
            Assert.Equal(0, s.CSV_Map_Fajr);
            Assert.Equal(1, s.CSV_Map_Shuruq);
            Assert.Equal(-1, s.CSV_Map_Dhuhr);
            vm.Cancel.Execute(null);
        }
    }
}
