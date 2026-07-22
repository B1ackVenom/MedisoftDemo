// Services/DispatchVerificationService.cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MedisoftDemo.Data;
using MedisoftDemo.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MedisoftDemo.Services
{
    public class DispatchVerificationService
    {
        private readonly ILogger<DispatchVerificationService> _logger;
        private readonly DispatchStockService _stockService;
        private readonly UIStateService _uiState;
        private readonly IServiceScopeFactory _scopeFactory;

        private Dictionary<string, DispatchProgress> _progressDict = new();
        private HashSet<string> _scannedFingerprints = new();
        private bool _isSessionActive = false;

        public event Action? OnStateChanged;

        public DispatchVerificationService(
            ILogger<DispatchVerificationService> logger,
            DispatchStockService stockService,
            UIStateService uiState,
            IServiceScopeFactory scopeFactory)
        {
            _logger = logger;
            _stockService = stockService;
            _uiState = uiState;
            _scopeFactory = scopeFactory;
        }

        public async void StartNewSession(List<DispatchSummaryItem> items)
        {
            _progressDict = new Dictionary<string, DispatchProgress>();
            _scannedFingerprints.Clear();
            _isSessionActive = true;

            using (var scope = _scopeFactory.CreateScope())
            {
                var repo = scope.ServiceProvider.GetRequiredService<IMedicineRepository>();

                foreach (var item in items)
                {
                    var productCode = await repo.GetProductCodeByNameAsync(item.MedicineName);

                    var progress = new DispatchProgress
                    {
                        Item = item with { ProductCode = productCode ?? "-" },
                        ScannedQty = 0,
                        IsCompleted = false,
                        CurrentStock = 0
                    };

                    if (!string.IsNullOrEmpty(productCode))
                    {
                        var stock = await _stockService.GetCurrentStockAsync(productCode, item.Batch);
                        progress.CurrentStock = stock;

                        if (stock < item.RequiredQty)
                        {
                            progress.IsStockShortage = true;
                        }
                    }

                    _progressDict[item.UniqueKey] = progress;
                }
            }

            _logger.LogInformation("Dispatch session started with {Count} items. Stock shortage checks completed.", items.Count);
            NotifyStateChanged();
        }

        public void EndSession(bool archive = false)
        {
            _isSessionActive = false;
            _progressDict.Clear();
            _scannedFingerprints.Clear();
            NotifyStateChanged();
        }

        public List<DispatchProgress> GetCurrentProgress() => _progressDict.Values.ToList();

        // 🟢 CHANGED: Now returns bool (True = Counter Incremented, False = Rejected/Warning)
        public async Task<bool> ProcessScanAsync(string medicineName, string batch, decimal mrp, string productCode)
        {
            if (!_isSessionActive)
            {
                _uiState.OpenWarning("No Active Dispatch", "Please start a dispatch session first.", "warning");
                return false;
            }

            var key = $"{medicineName}_{batch}_{mrp}";

            if (!_progressDict.TryGetValue(key, out var progress))
            {
                _uiState.OpenWarning("Unknown Dispatch Medicine",
                    $"{medicineName} (Batch: {batch}, MRP: {mrp}) is not in the current dispatch summary.",
                    "error");
                return false;
            }

            if (progress.IsCompleted)
            {
                _uiState.OpenWarning("Item Already Completed",
                    $"The dispatch for {progress.Item.MedicineName} (Batch: {progress.Item.Batch}) is already complete. No further scans allowed.",
                    "warning");
                return false;
            }

            var fingerprint = $"{key}_{DateTime.Now:yyyyMMddHHmmssfff}";
            if (_scannedFingerprints.Contains(fingerprint))
            {
                _uiState.OpenWarning("Duplicate Scan", "This strip has already been scanned.", "warning");
                return false;
            }
            _scannedFingerprints.Add(fingerprint);

            var stock = await _stockService.GetCurrentStockAsync(productCode, batch);
            progress.CurrentStock = stock;

            if (stock <= 0)
            {
                progress.IsStockShortage = true;
                _uiState.OpenWarning("Insufficient Physical Stock",
                    $"Physical stock is depleted (0 units). Cannot dispatch {medicineName}.",
                    "danger");
                NotifyStateChanged();
                return false;
            }

            if (progress.ScannedQty + 1 > stock)
            {
                progress.IsStockShortage = true;
                _uiState.OpenWarning("Insufficient Physical Stock",
                    $"Only {stock} units remain in Physical Stock. You attempted to scan the {progress.ScannedQty + 1}th unit.",
                    "danger");
                NotifyStateChanged();
                return false;
            }

            progress.IsStockShortage = false;

            if (progress.ScannedQty >= progress.Item.RequiredQty)
            {
                progress.IsOverScanned = true;
                _uiState.OpenWarning("Over Scan Warning",
                    $"You have scanned {progress.ScannedQty + 1} of {progress.Item.RequiredQty} required. Please verify.",
                    "warning");
                progress.ScannedQty++;
            }
            else
            {
                progress.ScannedQty++;
                progress.IsOverScanned = false;
            }

            if (progress.ScannedQty >= progress.Item.RequiredQty)
            {
                progress.IsCompleted = true;
                progress.IsOverScanned = false;
            }

            NotifyStateChanged();

            if (_progressDict.Values.All(p => p.IsCompleted))
            {
                _uiState.OpenWarning("Dispatch Complete", "All items have been scanned successfully.", "success");
            }

            // 🟢 Success: Counter incremented properly
            return true;
        }

        public bool TryCompleteDispatch(out List<DispatchProgress> incomplete)
        {
            incomplete = _progressDict.Values.Where(p => !p.IsCompleted).ToList();
            if (incomplete.Any())
            {
                _uiState.OpenWarning("Dispatch Incomplete",
                    $"The following items are pending: {string.Join(", ", incomplete.Select(p => p.Item.MedicineName))}",
                    "warning");
                return false;
            }
            return true;
        }

        private void NotifyStateChanged() => OnStateChanged?.Invoke();
    }
}