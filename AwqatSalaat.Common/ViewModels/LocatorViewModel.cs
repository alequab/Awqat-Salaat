using AwqatSalaat.Data;
using AwqatSalaat.Helpers;
using AwqatSalaat.Properties;
using AwqatSalaat.Services.Nominatim;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace AwqatSalaat.ViewModels
{
    public class LocatorViewModel : ObservableObject
    {
        private bool isBusy;
        private bool isChecking;
        private bool pendingCheck;
        private string query;
        private string error;
        private IList<Place> places;
        private Place selectedPlace;
        private Place pendingPlace;
        private CancellationTokenSource cancellationTokenSource;
        private readonly Settings settings;

        // Tests replace the API calls
        internal Func<string, CancellationToken, Task<Place[]>> Search = NominatimClient.Search;
        internal Func<decimal, decimal, CancellationToken, Task<Place>> Reverse = NominatimClient.Reverse;

        public bool DetectByCountryCode
        {
            get => settings.LocationDetection == LocationDetectionMode.ByCountryCode;
            set
            {
                if (value)
                {
                    settings.LocationDetection = LocationDetectionMode.ByCountryCode;
                }
            }
        }
        public bool DetectByCoordinates
        {
            get => settings.LocationDetection == LocationDetectionMode.ByCoordinates;
            set
            {
                if (value)
                {
                    settings.LocationDetection = LocationDetectionMode.ByCoordinates;
                }
            }
        }
        public bool DetectByQuery
        {
            get => settings.LocationDetection == LocationDetectionMode.ByQuery;
            set
            {
                if (value)
                {
                    settings.LocationDetection = LocationDetectionMode.ByQuery;
                }
            }
        }
        public bool HasPlaces => places?.Count > 0;
        public bool HasQuery => !string.IsNullOrWhiteSpace(query);
        public bool HasError => !string.IsNullOrWhiteSpace(error);
        public bool HasCheckResult => !(pendingPlace is null);
        public bool IsBusy { get => isBusy; private set => SetProperty(ref isBusy, value); }
        public bool IsChecking { get => isChecking; private set => SetProperty(ref isChecking, value); }
        public bool PendingCheck { get => pendingCheck; private set => SetProperty(ref pendingCheck, value); }
        public string SearchQuery { get => query; set { SetProperty(ref query, value); OnPropertyChanged(nameof(HasQuery)); Query(value); } }
        public string Error { get => error; private set { SetProperty(ref error, value); OnPropertyChanged(nameof(HasError)); } }
        public IList<Place> Places { get => places; private set { SetProperty(ref places, value); OnPropertyChanged(nameof(HasPlaces)); } }
        public Place PendingPlace { get => pendingPlace; private set { SetProperty(ref pendingPlace, value); OnPropertyChanged(nameof(HasCheckResult)); } }
        public Place SelectedPlace { get => selectedPlace; set => SetPlace(value); }

        public ICommand Check { get; }
        public ICommand ConfirmCheck { get; }
        public ICommand CancelCheck { get; }

        public LocatorViewModel(Settings settings)
        {
            Check = new RelayCommand(o => CheckExecute());
            ConfirmCheck = new RelayCommand(ConfirmCheckExecute);
            CancelCheck = new RelayCommand(CancelCheckExecute);

            this.settings = settings;
            settings.PropertyChanged += Settings_PropertyChanged;
        }

        private void Settings_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(settings.LocationDetection))
            {
                OnPropertyChanged(nameof(DetectByCountryCode));
                OnPropertyChanged(nameof(DetectByCoordinates));
                OnPropertyChanged(nameof(DetectByQuery));

                if (!DetectByCoordinates && PendingCheck)
                {
                    CancelCheckExecute(null);
                }
            }
        }

        private void ConfirmCheckExecute(object obj)
        {
            Log.Debug("ConfirmCheck invoked");
            SetPlace(pendingPlace);
            PendingPlace = null;
            PendingCheck = false;
        }

        private void CancelCheckExecute(object obj)
        {
            Log.Debug("CancelCheck invoked");
            cancellationTokenSource?.Cancel();
            PendingCheck = false;

            Reset();
        }

        private async Task CheckExecute()
        {
            Log.Debug("Check invoked");
            cancellationTokenSource?.Cancel();
            var cts = new CancellationTokenSource();
            cancellationTokenSource = cts;

            try
            {
                Reset();

                IsBusy = false; // a running search was cancelled above
                IsChecking = true;
                PendingCheck = true;
                var result = await Reverse(settings.Latitude, settings.Longitude, cts.Token);

                if (!cts.IsCancellationRequested && IsValidPlace(result))
                {
                    PendingPlace = result;
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Log.Error(ex, $"Checking coords failed: {ex.Message}");
                Error = GetErrorMessage(ex);
            }
            finally
            {
                // A newer check or search may be running
                if (cancellationTokenSource == cts)
                {
                    IsChecking = false;
                    cancellationTokenSource = null;
                }
            }
        }

        private async Task Query(string query)
        {
            Log.Debug($"Querying for a location: {query}");
            cancellationTokenSource?.Cancel();
            var cts = new CancellationTokenSource();
            cancellationTokenSource = cts;

            try
            {
                Reset();
                IsChecking = false; // a running check was cancelled above

                if (!string.IsNullOrEmpty(query))
                {
                    IsBusy = true;

                    var result = await Search(query, cts.Token);

                    if (cts.IsCancellationRequested)
                    {
                        return;
                    }

                    Places = result?.Where(IsValidPlace).ToArray();
                    Log.Debug("Found: " + (places is null ? "None" : $"{places.Count} places"));
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Log.Error(ex, $"Querying failed: {ex.Message}");
                Error = GetErrorMessage(ex);
            }
            finally
            {
                // A newer search may be running
                if (cancellationTokenSource == cts)
                {
                    IsBusy = false;
                    cancellationTokenSource = null;
                }
            }
        }

        // HttpClient throws HttpRequestException when offline and TaskCanceledException on a timeout
        private static string GetErrorMessage(Exception ex)
            => ex is HttpRequestException || ex is OperationCanceledException ? "Could not reach the server." : ex.Message;

        private bool IsValidPlace(Place place)
        {
            return !string.IsNullOrEmpty(place.Address?.City)
                && CountriesProvider.GetCountries().Any(c => string.Equals(c.Code, place.Address.CountryCode, StringComparison.OrdinalIgnoreCase));
        }

        private void Reset()
        {
            Error = null;
            Places = null;
            SelectedPlace = null;
            PendingPlace = null;
        }

        private void SetPlace(Place place)
        {
            Log.Debug("Setting place {@place}", place);
            selectedPlace = place;
            OnPropertyChanged(nameof(SelectedPlace));

            if (place is null)
            {
                return;
            }

            settings.CountryCode = place.Address.CountryCode.ToUpper();
            settings.City = place.Address.City;
            settings.ZipCode = null;
            settings.Latitude = place.Latitude;
            settings.Longitude = place.Longitude;
        }

        ~LocatorViewModel()
        {
            settings.PropertyChanged -= Settings_PropertyChanged;
        }
    }
}
