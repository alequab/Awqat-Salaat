using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using AwqatSalaat.Services.Nominatim;
using AwqatSalaat.ViewModels;
using Newtonsoft.Json;
using Xunit;

namespace AwqatSalaat.Settings.Tests
{
    public sealed class LocatorTests : IDisposable
    {
        private readonly LocatorViewModel vm = new LocatorViewModel(Properties.Settings.Default);

        public void Dispose() => Properties.Settings.Default.Reset();

        [Fact]
        public void LateAnswerOfAnOlderSearch_IsIgnored()
        {
            // The older request has already been answered when it is cancelled, so it doesn't throw
            var first = new TaskCompletionSource<Place[]>();
            var second = new TaskCompletionSource<Place[]>();
            vm.Search = (query, _) => query == "Cai" ? first.Task : second.Task;

            vm.SearchQuery = "Cai";
            vm.SearchQuery = "Oran";
            first.SetResult(new[] { NewPlace("Cairo", "eg") });

            Assert.True(vm.IsBusy);
            Assert.Null(vm.Places);

            second.SetResult(new[] { NewPlace("Oran", "dz") });

            Assert.False(vm.IsBusy);
            Assert.Equal("Oran", vm.Places.Single().Address.City);
        }

        [Fact]
        public void OlderSearchEnding_KeepsTheNewerOneCancellable()
        {
            var first = new TaskCompletionSource<Place[]>();
            var second = new TaskCompletionSource<Place[]>();
            bool secondCancelled = false;
            vm.Search = (query, token) =>
            {
                if (query == "a") return first.Task;
                token.Register(() => secondCancelled = true);
                return second.Task;
            };

            vm.SearchQuery = "a";
            vm.SearchQuery = "ab";
            first.SetCanceled();
            vm.SearchQuery = null;

            Assert.True(secondCancelled);
            Assert.False(vm.IsBusy);
        }

        [Fact]
        public void SearchWhileOffline_ShowsAnError()
        {
            vm.Search = (query, _) => Task.FromException<Place[]>(new HttpRequestException());

            vm.SearchQuery = "Cairo";

            Assert.True(vm.HasError);
            Assert.False(vm.IsBusy);
        }

        [Fact]
        public void CheckWhileOffline_ShowsAnError()
        {
            vm.Reverse = (lat, lon, _) => Task.FromException<Place>(new TaskCanceledException());

            vm.Check.Execute(null);

            Assert.True(vm.HasError);
            Assert.False(vm.IsChecking);
        }

        private static Place NewPlace(string city, string country)
            => JsonConvert.DeserializeObject<Place>(JsonConvert.SerializeObject(new { lat = "1", lon = "2", display_name = city, address = new { city, country_code = country } }));
    }
}
