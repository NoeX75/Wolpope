using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Wolpope.Helpers;
using Wolpope.Services.Diagnostics;
using Wolpope.Services.Storage;
using Wolpope.Services.Wallhaven;

namespace Wolpope.ViewModels
{
    public sealed class BrowserTargetOption
    {
        public string Title { get; }
        public string TargetId { get; }

        public BrowserTargetOption(string title, string targetId)
        {
            Title = title;
            TargetId = targetId;
        }
    }

    public sealed class WallhavenBrowseCardItem : INotifyPropertyChanged
    {
        public WallhavenBrowseEntry Entry { get; }
        public string Id => Entry.Id;
        public string Resolution => Entry.Resolution;

        private BitmapImage? _thumbnail;
        public BitmapImage? Thumbnail
        {
            get => _thumbnail;
            set { _thumbnail = value; OnPropertyChanged(); }
        }

        private bool _isFavorite;
        public bool IsFavorite
        {
            get => _isFavorite;
            set { _isFavorite = value; OnPropertyChanged(); }
        }

        private bool _isWorking;
        public bool IsWorking
        {
            get => _isWorking;
            set { _isWorking = value; OnPropertyChanged(); }
        }

        public WallhavenBrowseCardItem(WallhavenBrowseEntry entry)
        {
            Entry = entry;
            _isFavorite = FavoritesService.IsFavorite(entry.ImageUrl);
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public partial class MainViewModel
    {
        private CancellationTokenSource? _browserCts;
        private string _browserRandomSeed = "";

        public ObservableCollection<string> BrowserSortOptions { get; } = new()
        {
            "Popular (All)",
            "Toplist (1Y)",
            "Random",
            "Views",
            "Latest"
        };

        public ObservableCollection<BrowserTargetOption> BrowserTargetOptions { get; } = new();
        public ObservableCollection<WallhavenBrowseCardItem> BrowserResults { get; } = new();

        public event EventHandler? BrowserPageLoaded;

        private bool _isWallhavenBrowserOpen;
        public bool IsWallhavenBrowserOpen
        {
            get => _isWallhavenBrowserOpen;
            set => SetField(ref _isWallhavenBrowserOpen, value);
        }

        private string _browserQuery = "";
        public string BrowserQuery
        {
            get => _browserQuery;
            set => SetField(ref _browserQuery, value);
        }

        private string _selectedBrowserSort = "Popular (All)";
        public string SelectedBrowserSort
        {
            get => _selectedBrowserSort;
            set
            {
                if (SetField(ref _selectedBrowserSort, value) && IsWallhavenBrowserOpen)
                {
                    _ = LoadBrowserPageAsync(1, generateNewSeed: true);
                }
            }
        }

        private bool _browserMatchTargetFilter = true;
        public bool BrowserMatchTargetFilter
        {
            get => _browserMatchTargetFilter;
            set
            {
                if (SetField(ref _browserMatchTargetFilter, value) && IsWallhavenBrowserOpen)
                {
                    _ = LoadBrowserPageAsync(1, generateNewSeed: false);
                }
            }
        }

        private BrowserTargetOption? _selectedBrowserTarget;
        public BrowserTargetOption? SelectedBrowserTarget
        {
            get => _selectedBrowserTarget;
            set
            {
                if (SetField(ref _selectedBrowserTarget, value) && IsWallhavenBrowserOpen && BrowserMatchTargetFilter)
                {
                    _ = LoadBrowserPageAsync(1, generateNewSeed: false);
                }
            }
        }

        private bool _isBrowserLoading;
        public bool IsBrowserLoading
        {
            get => _isBrowserLoading;
            set
            {
                if (SetField(ref _isBrowserLoading, value))
                {
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        private string _browserStatusText = "Ready";
        public string BrowserStatusText
        {
            get => _browserStatusText;
            set => SetField(ref _browserStatusText, value);
        }

        private int _browserCurrentPage = 1;
        public int BrowserCurrentPage
        {
            get => _browserCurrentPage;
            set
            {
                if (SetField(ref _browserCurrentPage, value))
                {
                    _browserPageInput = value.ToString();
                    OnPropertyChanged(nameof(BrowserPageInput));
                    OnPropertyChanged(nameof(BrowserPageSummary));
                    OnPropertyChanged(nameof(CanBrowserPrevPage));
                    OnPropertyChanged(nameof(CanBrowserNextPage));
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        private string _browserPageInput = "1";
        public string BrowserPageInput
        {
            get => _browserPageInput;
            set => SetField(ref _browserPageInput, value);
        }

        private int _browserTotalPages = 1;
        public int BrowserTotalPages
        {
            get => _browserTotalPages;
            set
            {
                if (SetField(ref _browserTotalPages, value))
                {
                    OnPropertyChanged(nameof(BrowserPageSummary));
                    OnPropertyChanged(nameof(BrowserTotalPagesText));
                    OnPropertyChanged(nameof(CanBrowserPrevPage));
                    OnPropertyChanged(nameof(CanBrowserNextPage));
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        private bool IsRandomBrowserSort => string.Equals(SelectedBrowserSort, "Random", StringComparison.OrdinalIgnoreCase);

        public string BrowserPageSummary => $"{BrowserCurrentPage} / {BrowserTotalPages}";
        public string BrowserTotalPagesText => $"/ {BrowserTotalPages}";
        public bool CanBrowserPrevPage => !IsBrowserLoading && BrowserCurrentPage > 1;
        public bool CanBrowserNextPage => !IsBrowserLoading && (BrowserCurrentPage < BrowserTotalPages || IsRandomBrowserSort);

        public RelayCommand OpenWallhavenBrowserCommand { get; private set; } = null!;
        public RelayCommand CloseWallhavenBrowserCommand { get; private set; } = null!;
        public RelayCommand SearchWallhavenBrowserCommand { get; private set; } = null!;
        public RelayCommand BrowserPrevTwoCommand { get; private set; } = null!;
        public RelayCommand BrowserPrevPageCommand { get; private set; } = null!;
        public RelayCommand BrowserNextPageCommand { get; private set; } = null!;
        public RelayCommand BrowserNextTwoCommand { get; private set; } = null!;
        public RelayCommand<WallhavenBrowseCardItem> ApplyBrowserItemCommand { get; private set; } = null!;
        public RelayCommand<WallhavenBrowseCardItem> FavoriteBrowserItemCommand { get; private set; } = null!;
        public RelayCommand<WallhavenBrowseCardItem> PreviewBrowserItemCommand { get; private set; } = null!;
        public RelayCommand<WallhavenBrowseCardItem> OpenBrowserItemPageCommand { get; private set; } = null!;

        private void InitializeBrowserFeatures()
        {
            OpenWallhavenBrowserCommand = new RelayCommand(OpenWallhavenBrowser);
            CloseWallhavenBrowserCommand = new RelayCommand(CloseWallhavenBrowser);
            SearchWallhavenBrowserCommand = new RelayCommand(() => _ = LoadBrowserPageAsync(1, generateNewSeed: true));
            BrowserPrevTwoCommand = new RelayCommand(() => _ = LoadBrowserPageAsync(Math.Max(1, BrowserCurrentPage - 2), false), () => CanBrowserPrevPage);
            BrowserPrevPageCommand = new RelayCommand(() => _ = LoadBrowserPageAsync(Math.Max(1, BrowserCurrentPage - 1), false), () => CanBrowserPrevPage);
            BrowserNextPageCommand = new RelayCommand(() => StepBrowserForward(1), () => CanBrowserNextPage);
            BrowserNextTwoCommand = new RelayCommand(() => StepBrowserForward(2), () => CanBrowserNextPage);
            ApplyBrowserItemCommand = new RelayCommand<WallhavenBrowseCardItem>(item =>
            {
                if (item != null) _ = ApplyBrowserItemAsync(item);
            });
            FavoriteBrowserItemCommand = new RelayCommand<WallhavenBrowseCardItem>(item =>
            {
                if (item != null) _ = ToggleFavoriteBrowserItemAsync(item);
            });
            PreviewBrowserItemCommand = new RelayCommand<WallhavenBrowseCardItem>(item =>
            {
                if (item != null) _ = PreviewBrowserItemFullAsync(item);
            });
            OpenBrowserItemPageCommand = new RelayCommand<WallhavenBrowseCardItem>(item =>
            {
                if (item != null && !string.IsNullOrWhiteSpace(item.Entry.PageUrl))
                {
                    Process.Start(new ProcessStartInfo(item.Entry.PageUrl) { UseShellExecute = true });
                }
            });
        }

        private void SyncBrowserTargets()
        {
            var oldTargetId = SelectedBrowserTarget?.TargetId ?? SelectedPreviewTab?.TargetId ?? "desktop";
            var desired = new List<BrowserTargetOption> { new("Desktop (All)", "desktop") };

            if ((IsPerMonitor || RandomForMonitors) && CanUsePerMonitor)
            {
                for (int i = 0; i < Monitors.Count; i++)
                {
                    desired.Add(new BrowserTargetOption(Monitors[i].DisplayName, $"monitor{i}"));
                }
            }

            desired.Add(new BrowserTargetOption("Lock Screen", "lockscreen"));

            bool unchanged = BrowserTargetOptions.Count == desired.Count;
            if (unchanged)
            {
                for (int i = 0; i < desired.Count; i++)
                {
                    if (!string.Equals(BrowserTargetOptions[i].TargetId, desired[i].TargetId, StringComparison.Ordinal) ||
                        !string.Equals(BrowserTargetOptions[i].Title, desired[i].Title, StringComparison.Ordinal))
                    {
                        unchanged = false;
                        break;
                    }
                }
            }

            if (!unchanged)
            {
                BrowserTargetOptions.Clear();
                foreach (var opt in desired)
                    BrowserTargetOptions.Add(opt);
            }

            _selectedBrowserTarget = BrowserTargetOptions.FirstOrDefault(o => string.Equals(o.TargetId, oldTargetId, StringComparison.OrdinalIgnoreCase))
                                   ?? BrowserTargetOptions.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedBrowserTarget));
        }

        private void OpenWallhavenBrowser()
        {
            SyncBrowserTargets();
            if (SelectedPreviewTab != null)
            {
                var matching = BrowserTargetOptions.FirstOrDefault(o =>
                    string.Equals(o.TargetId, SelectedPreviewTab.TargetId, StringComparison.OrdinalIgnoreCase));
                if (matching != null)
                {
                    _selectedBrowserTarget = matching;
                    OnPropertyChanged(nameof(SelectedBrowserTarget));
                }
            }

            IsWallhavenBrowserOpen = true;
            if (BrowserResults.Count == 0 && !IsBrowserLoading)
            {
                _ = LoadBrowserPageAsync(1, generateNewSeed: true);
            }
        }

        private void CloseWallhavenBrowser()
        {
            IsWallhavenBrowserOpen = false;
        }

        private void OnBrowserFilterSettingsChanged()
        {
            if (_isLoadingSettings) return;
            if (IsWallhavenBrowserOpen)
            {
                _ = LoadBrowserPageAsync(1, generateNewSeed: false);
            }
            else if (BrowserResults.Count > 0)
            {
                BrowserResults.Clear();
                BrowserCurrentPage = 1;
                BrowserTotalPages = 1;
            }
        }

        private (string? ratio, string? resolution) GetBrowserFilterCriteria()
        {
            if (!BrowserMatchTargetFilter)
                return (null, null);

            string targetId = SelectedBrowserTarget?.TargetId ?? "desktop";
            if (targetId.Equals("lockscreen", StringComparison.OrdinalIgnoreCase))
            {
                return (LockScreenDisplaySettings?.EffectiveAspectRatio, LockScreenDisplaySettings?.EffectiveResolution);
            }

            if (targetId.StartsWith("monitor", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(targetId.Substring(7), out int idx) &&
                idx >= 0 && idx < Monitors.Count)
            {
                return (Monitors[idx].EffectiveAspectRatio, Monitors[idx].EffectiveResolution);
            }

            bool includeLock = !(IsLockScreenSeparate || RandomForLockScreen);
            return GetHighestCriteriaDisplayFilter(includeLock);
        }

        private void StepBrowserForward(int delta)
        {
            int target = BrowserCurrentPage + delta;
            if (target > BrowserTotalPages)
            {
                if (IsRandomBrowserSort)
                {
                    _ = LoadBrowserPageAsync(1, generateNewSeed: true);
                    return;
                }
                target = BrowserTotalPages;
            }
            if (target != BrowserCurrentPage)
            {
                _ = LoadBrowserPageAsync(target, false);
            }
        }

        public void JumpToBrowserPageInput()
        {
            var raw = (BrowserPageInput ?? "").Trim();
            if (!int.TryParse(raw, out int parsed) || parsed < 1)
            {
                ResetBrowserPageInput();
                return;
            }

            int maxPage = Math.Max(1, BrowserTotalPages);
            int target = Math.Min(parsed, maxPage);
            BrowserPageInput = target.ToString();

            if (target != BrowserCurrentPage)
            {
                _ = LoadBrowserPageAsync(target, false);
            }
        }

        public void ResetBrowserPageInput()
        {
            BrowserPageInput = BrowserCurrentPage.ToString();
        }

        public async Task LoadBrowserPageAsync(int page, bool generateNewSeed)
        {
            _browserCts?.Cancel();
            _browserCts?.Dispose();
            var cts = new CancellationTokenSource();
            _browserCts = cts;

            if (generateNewSeed || string.IsNullOrEmpty(_browserRandomSeed))
            {
                const string chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
                var r = new Random();
                _browserRandomSeed = new string(Enumerable.Range(0, 6).Select(_ => chars[r.Next(chars.Length)]).ToArray());
            }

            page = Math.Max(1, page);
            IsBrowserLoading = true;
            BrowserStatusText = "Loading wallpapers…";

            try
            {
                var (ratio, resolution) = GetBrowserFilterCriteria();
                var result = await WallhavenService.BrowseWallpapersAsync(
                    BrowserQuery,
                    SelectedBrowserSort,
                    ratio,
                    resolution,
                    GetEffectiveWallhavenPurity(),
                    GetEffectiveWallhavenCategories(),
                    WallhavenApiKey,
                    page,
                    _browserRandomSeed,
                    cts.Token);

                if (cts.IsCancellationRequested) return;

                BrowserResults.Clear();
                foreach (var entry in result.Items)
                {
                    var card = new WallhavenBrowseCardItem(entry);
                    BrowserResults.Add(card);
                    _ = LoadBrowserCardThumbAsync(card, cts.Token);
                }

                BrowserCurrentPage = result.CurrentPage;
                BrowserTotalPages = result.LastPage;
                BrowserPageInput = result.CurrentPage.ToString();

                if (result.NetworkError)
                    BrowserStatusText = "No internet connection";
                else if (BrowserResults.Count == 0)
                    BrowserStatusText = "No wallpapers found for this query/filter";
                else
                    BrowserStatusText = $"{BrowserResults.Count} results";

                BrowserPageLoaded?.Invoke(this, EventArgs.Empty);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                AppLogger.Warn($"LoadBrowserPageAsync error: {ex.Message}");
                BrowserStatusText = "Search error";
            }
            finally
            {
                if (ReferenceEquals(_browserCts, cts))
                    IsBrowserLoading = false;
            }
        }

        private async Task LoadBrowserCardThumbAsync(WallhavenBrowseCardItem card, CancellationToken token)
        {
            await _favDecodeSemaphore.WaitAsync(token);
            try
            {
                if (token.IsCancellationRequested) return;
                var bmp = await WallhavenService.LoadRemoteThumbnailAsync(card.Entry.ThumbUrl, 320, token);
                if (bmp != null && !token.IsCancellationRequested)
                {
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        card.Thumbnail = bmp;
                    }));
                }
            }
            catch { }
            finally
            {
                _favDecodeSemaphore.Release();
            }
        }

        private async Task<string?> DownloadBrowserEntryToCacheAsync(WallhavenBrowseCardItem card, string prefix)
        {
            var favExisting = FavoritesService.GetFavoritePath(card.Entry.ImageUrl);
            if (!string.IsNullOrEmpty(favExisting) && File.Exists(favExisting))
            {
                var cachedFav = Path.Combine(CacheService.CacheDir, $"{prefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{FavoritesService.ExtractBaseName(favExisting)}");
                File.Copy(favExisting, cachedFav, true);
                return cachedFav;
            }

            return await WallhavenService.DownloadImageAsync(card.Entry.ImageUrl, prefix);
        }

        private async Task ApplyBrowserItemAsync(WallhavenBrowseCardItem card)
        {
            if (card.IsWorking) return;
            card.IsWorking = true;
            string targetId = SelectedBrowserTarget?.TargetId ?? "desktop";
            BrowserStatusText = $"Downloading #{card.Id}…";

            try
            {
                var path = await DownloadBrowserEntryToCacheAsync(card, targetId);
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    await ApplyCachedFileToTargetAsync(path, targetId, "Applied", card.Entry.ImageUrl);
                    BrowserStatusText = $"Applied #{card.Id}";
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"ApplyBrowserItemAsync error: {ex.Message}");
                BrowserStatusText = $"Failed to apply #{card.Id}";
                StatusText = $"Failed to apply wallpaper: {ex.Message}";
            }
            finally
            {
                card.IsWorking = false;
            }
        }

        private async Task ToggleFavoriteBrowserItemAsync(WallhavenBrowseCardItem card)
        {
            if (card.IsWorking) return;
            card.IsWorking = true;
            try
            {
                if (card.IsFavorite || FavoritesService.IsFavorite(card.Entry.ImageUrl))
                {
                    FavoritesService.RemoveFromFavoritesBySourcePath(card.Entry.ImageUrl);
                    card.IsFavorite = false;
                    BrowserStatusText = $"Removed #{card.Id} from Favorites";
                }
                else
                {
                    BrowserStatusText = $"Saving #{card.Id} to Favorites…";
                    var tempPath = await DownloadBrowserEntryToCacheAsync(card, "favtmp");
                    if (!string.IsNullOrEmpty(tempPath) && File.Exists(tempPath))
                    {
                        FavoritesService.AddToFavorites(tempPath);
                        if (Path.GetFileName(tempPath).StartsWith("favtmp_", StringComparison.OrdinalIgnoreCase))
                        {
                            try { File.Delete(tempPath); } catch { }
                        }
                        card.IsFavorite = true;
                        BrowserStatusText = $"Saved #{card.Id} to Favorites";
                    }
                }

                LoadFavorites();
                if (_currentWallpaperPath != null)
                {
                    IsCurrentWallpaperFavorite = FavoritesService.IsFavorite(_currentWallpaperPath);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"ToggleFavoriteBrowserItemAsync error: {ex.Message}");
                BrowserStatusText = $"Favorite failed for #{card.Id}";
            }
            finally
            {
                card.IsWorking = false;
            }
        }

        private async Task PreviewBrowserItemFullAsync(WallhavenBrowseCardItem card)
        {
            if (card.IsWorking) return;
            card.IsWorking = true;
            BrowserStatusText = $"Opening #{card.Id} in full resolution…";

            try
            {
                var existingFav = FavoritesService.GetFavoritePath(card.Entry.ImageUrl);
                string? fullPath = (!string.IsNullOrEmpty(existingFav) && File.Exists(existingFav))
                    ? existingFav
                    : await DownloadBrowserEntryToCacheAsync(card, "preview");

                if (!string.IsNullOrEmpty(fullPath) && File.Exists(fullPath))
                {
                    FullWindowPreviewTitle = $"wallhaven-{card.Id} ({card.Resolution})";
                    FullWindowPreviewImage = LoadBitmapFromPath(fullPath, 0);
                    IsPreviewInfoVisible = true;
                    IsFullWindowPreviewOpen = true;
                    BrowserStatusText = $"{BrowserResults.Count} results";
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"PreviewBrowserItemFullAsync error: {ex.Message}");
                BrowserStatusText = $"Preview failed for #{card.Id}";
            }
            finally
            {
                card.IsWorking = false;
            }
        }
    }
}
