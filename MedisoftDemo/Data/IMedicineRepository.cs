// Data/IMedicineRepository.cs
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MedisoftDemo.Data
{
    public enum VerificationStatus
    {
        MATCHED,
        UNKNOWN_PRODUCT,
        MULTIPLE_MATCHES,
        MEDICINE_REJECTED,
        EXPIRED_PRODUCT,
        OCR_FAILED
    }

    public class MedicineMatchedDetails
    {
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
    }

    public class MedicineVerificationResult
    {
        public VerificationStatus Status { get; set; }
        public List<MedicineMatchedDetails> Matches { get; set; } = new List<MedicineMatchedDetails>();
        public string Reason { get; set; } = string.Empty;
    }

    public interface IMedicineRepository
    {
        /// <summary>
        /// Queries the database using raw text parameters and validates medicine availability via advanced repository workflow rules.
        /// </summary>
        Task<MedicineVerificationResult> GetProductByOcrDataAsync(string batch, decimal mrp, string expiryDateStr);

        // 🟢 NEW: Looks up ProductCode from ProductMaster using MedicineName
        Task<string?> GetProductCodeByNameAsync(string medicineName);
    }
}