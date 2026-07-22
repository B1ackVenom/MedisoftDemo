// Shared/DispatchRecords.cs
using System;
using System.Collections.Generic;

namespace MedisoftDemo.Shared
{
    public record DispatchSummaryItem
    {
        public string MedicineName { get; init; } = string.Empty;
        public string Batch { get; init; } = string.Empty;
        public string MfgDate { get; init; } = string.Empty; // 🟢 ADDED MFG DATE
        public string Expiry { get; init; } = string.Empty;
        public decimal Mrp { get; init; }
        public int RequiredQty { get; init; }

        public string ProductCode { get; init; } = string.Empty;

        public string UniqueKey => $"{MedicineName}_{Batch}_{Mrp}";
    }

    public record DispatchProgress
    {
        public DispatchSummaryItem Item { get; init; } = new DispatchSummaryItem();
        public int ScannedQty { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsOverScanned { get; set; }
        public bool IsStockShortage { get; set; }
        public int CurrentStock { get; set; }
    }

    public record DispatchSession
    {
        public string SessionId { get; init; } = Guid.NewGuid().ToString();
        public DateTime StartedAt { get; init; } = DateTime.Now;
        public DateTime? CompletedAt { get; init; }
        public List<DispatchProgress> Items { get; init; } = new();
        public bool IsComplete { get; init; }
    }
}