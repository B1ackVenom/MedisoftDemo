using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MedisoftDemo.Data;

namespace MedisoftDemo.Services
{
    public class UIStateService
    {
        // Thread-safe in-memory collection storing history records explicitly as named structural variables
        public List<(string ImageBase64, string MedicineName, string Batch, string MfgDate, string ExpiryDate, decimal Mrp, string ProductCode, string Status, double Confidence, string Time)> ScanHistory { get; } = new();

        // Notification multicast delegate to force UI components to refresh automatically
        public event Action? OnStateChanged;

        // Warning dialog state management variables
        public bool ShowWarningDialog { get; private set; }
        public string WarningTitle { get; private set; } = string.Empty;
        public string WarningMessage { get; private set; } = string.Empty;
        public string WarningSeverity { get; private set; } = string.Empty;

        // Medicine multiple match selection state management variables
        public bool ShowSelectionDialog { get; private set; }
        public List<MedicineMatchedDetails> PendingMatches { get; private set; } = new();
        private TaskCompletionSource<MedicineMatchedDetails?>? _selectionTcs;

        /// <summary>
        /// Resets all in-memory UI dashboard components back to their application startup defaults.
        /// </summary>
        public void ClearDashboardState()
        {
            lock (ScanHistory)
            {
                // 1. Clear every row from the results table
                ScanHistory.Clear();
            }

            // 2, 5, 6. Clear warning details, error indicators, confidence levels, and validation messages
            ShowWarningDialog = false;
            WarningTitle = string.Empty;
            WarningMessage = string.Empty;
            WarningSeverity = string.Empty;

            // 3. Clear any active or pending medicine selection matches
            ShowSelectionDialog = false;
            PendingMatches = new();

            // 7. Gracefully cancel any unresolved task completion threads safely without crashing application runtimes
            _selectionTcs?.TrySetResult(null);
            _selectionTcs = null;

            // Broadcast changes to reset the layout immediately without refreshing the browser window
            NotifyStateChanged();
        }

        /// <summary>
        /// Inserts a newly processed scan tuple variables row at the absolute top of the history list.
        /// </summary>
        public void AddScanRecord((string ImageBase64, string MedicineName, string Batch, string MfgDate, string ExpiryDate, decimal Mrp, string ProductCode, string Status, double Confidence, string Time) record)
        {
            lock (ScanHistory)
            {
                ScanHistory.Insert(0, record);
            }
            NotifyStateChanged();
        }

        public void OpenWarning(string title, string message, string severity)
        {
            WarningTitle = title;
            WarningMessage = message;
            WarningSeverity = severity;
            ShowWarningDialog = true;
            NotifyStateChanged();
        }

        public void CloseWarning()
        {
            ShowWarningDialog = false;
            NotifyStateChanged();
        }

        public Task<MedicineMatchedDetails?> OpenSelection(List<MedicineMatchedDetails> matches)
        {
            PendingMatches = matches;
            ShowSelectionDialog = true;
            _selectionTcs = new TaskCompletionSource<MedicineMatchedDetails?>();
            NotifyStateChanged();
            return _selectionTcs.Task;
        }

        public void ConfirmSelection(MedicineMatchedDetails selected)
        {
            ShowSelectionDialog = false;
            _selectionTcs?.TrySetResult(selected);
            NotifyStateChanged();
        }

        public void CancelSelection()
        {
            ShowSelectionDialog = false;
            _selectionTcs?.TrySetResult(null);
            NotifyStateChanged();
        }

        private void NotifyStateChanged() => OnStateChanged?.Invoke();
    }
}