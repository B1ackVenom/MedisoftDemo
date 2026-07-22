// Data/MedicineRepository.cs
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MedisoftDemo.Data
{
    public class MedicineRepository : IMedicineRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<MedicineRepository> _logger;

        public MedicineRepository(IConfiguration configuration, ILogger<MedicineRepository> logger)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
            _logger = logger;
        }

        public async Task<MedicineVerificationResult> GetProductByOcrDataAsync(string batch, decimal mrp, string expiryDateStr)
        {
            var result = new MedicineVerificationResult();

            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                var candidates = new List<(string ProductCode, string ProductName, decimal Mrp, decimal OldMrp, DateTime Expiry)>();

                // Step 1: Search PhysicalStock ONLY using BatchNo primary identifier
                string query = @"
                    SELECT ps.ProductCode, pm.ProductName, ps.Mrp, ps.OLDMrp, ps.Expiry 
                    FROM PhysicalStock ps
                    LEFT JOIN ProductMaster pm ON ps.ProductCode = pm.ProductCode
                    WHERE ps.BatchNo = @BatchNo";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.Add("@BatchNo", SqlDbType.VarChar, 100).Value = batch ?? (object)DBNull.Value;

                    using var reader = await command.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        string code = reader["ProductCode"]?.ToString() ?? "N/A";
                        string name = reader["ProductName"]?.ToString() ?? "UNKNOWN PRODUCT";
                        decimal dbMrp = reader["Mrp"] != DBNull.Value ? Convert.ToDecimal(reader["Mrp"]) : 0.00m;
                        decimal dbOldMrp = reader["OLDMrp"] != DBNull.Value ? Convert.ToDecimal(reader["OLDMrp"]) : 0.00m;
                        DateTime expiry = reader["Expiry"] != DBNull.Value ? Convert.ToDateTime(reader["Expiry"]) : DateTime.MinValue;

                        candidates.Add((code, name, dbMrp, dbOldMrp, expiry));
                    }
                }

                // If Batch does not exist, terminate workflow immediately
                if (candidates.Count == 0)
                {
                    result.Status = VerificationStatus.UNKNOWN_PRODUCT;
                    result.Reason = "Batch Number not found in inventory.";
                    return result;
                }

                // Validation Order 1: MRP Verification
                var mrpMatchedCandidates = candidates
                    .Where(c => c.Mrp == mrp || c.OldMrp == mrp)
                    .ToList();

                if (mrpMatchedCandidates.Count == 0)
                {
                    result.Status = VerificationStatus.MEDICINE_REJECTED;
                    result.Reason = "MRP does not match inventory.";
                    return result;
                }

                // Parse OCR Expiry layout formats safely
                DateTime? parsedExpiryDate = null;
                string[] formats = {
                    "MM/yyyy",
                    "MM/yy",
                    "MM-yyyy",
                    "MM-yy",
                    "dd/MM/yyyy",
                    "dd-MM-yyyy"
                };

                if (!string.IsNullOrEmpty(expiryDateStr))
                {
                    string cleanedExpiry = expiryDateStr.Trim();
                    if (DateTime.TryParseExact(cleanedExpiry, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime validDate))
                    {
                        parsedExpiryDate = validDate;
                    }
                    else
                    {
                        _logger.LogWarning("Expiry date string verification could not parse raw layout pattern format matching rules: {ExpiryStr}", expiryDateStr);
                    }
                }

                if (!parsedExpiryDate.HasValue)
                {
                    result.Status = VerificationStatus.MEDICINE_REJECTED;
                    result.Reason = "Invalid OCR expiry format.";
                    return result;
                }

                // Validation Order 2: Expiry Verification
                var expiryMatchedCandidates = mrpMatchedCandidates
                    .Where(c => c.Expiry.Date == parsedExpiryDate.Value.Date)
                    .ToList();

                if (expiryMatchedCandidates.Count == 0)
                {
                    result.Status = VerificationStatus.MEDICINE_REJECTED;
                    result.Reason = "Expiry does not match inventory.";
                    return result;
                }

                // Validation Order 3: Expired Product Verification (Filter out expired rows, fail only if no valid rows remain)
                var validCandidates = expiryMatchedCandidates
                    .Where(c => c.Expiry.Date >= DateTime.Today)
                    .ToList();

                if (validCandidates.Count == 0)
                {
                    result.Status = VerificationStatus.EXPIRED_PRODUCT;
                    result.Reason = "Medicine has expired.";
                    return result;
                }

                // Validation Order 4: Medicine Identification and distinct grouping using valid candidates
                var distinctProducts = validCandidates
                    .GroupBy(c => c.ProductCode)
                    .Select(g => new MedicineMatchedDetails
                    {
                        ProductCode = g.Key,
                        ProductName = g.First().ProductName
                    })
                    .ToList();

                if (distinctProducts.Count == 1)
                {
                    result.Status = VerificationStatus.MATCHED;
                    result.Matches = distinctProducts;
                }
                else
                {
                    result.Status = VerificationStatus.MULTIPLE_MATCHES;
                    result.Matches = distinctProducts;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Database lookup failure during medicine validation workflow.");
                throw;
            }

            return result;
        }

        // 🟢 NEW Implementation
        public async Task<string?> GetProductCodeByNameAsync(string medicineName)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                string query = @"SELECT TOP 1 ProductCode FROM ProductMaster WHERE ProductName = @ProductName";

                using var command = new SqlCommand(query, connection);
                command.Parameters.Add("@ProductName", SqlDbType.NVarChar, 200).Value = medicineName;

                var result = await command.ExecuteScalarAsync();
                return result?.ToString();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to fetch ProductCode for Medicine Name: {Name}", medicineName);
                return null;
            }
        }
    }
}