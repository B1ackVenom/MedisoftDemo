// Services/DispatchStockService.cs
using System.Data;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MedisoftDemo.Services
{
    public class DispatchStockService
    {
        private readonly string _connectionString;
        private readonly ILogger<DispatchStockService> _logger;

        public DispatchStockService(IConfiguration configuration, ILogger<DispatchStockService> logger)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
            _logger = logger;
        }

        public async Task<int> GetCurrentStockAsync(string productCode, string batchNo)
        {
            try
            {
                using var conn = new SqlConnection(_connectionString);
                await conn.OpenAsync();

                // 🟢 UPDATED: Changed FROM "Qty" TO "Quantity" to match your database schema
                string query = @"SELECT Quantity FROM PhysicalStock 
                                 WHERE ProductCode = @ProductCode AND BatchNo = @BatchNo";

                using var cmd = new SqlCommand(query, conn);
                cmd.Parameters.Add("@ProductCode", SqlDbType.VarChar, 50).Value = productCode;
                cmd.Parameters.Add("@BatchNo", SqlDbType.VarChar, 50).Value = batchNo;

                var result = await cmd.ExecuteScalarAsync();
                return result != null && result != DBNull.Value ? Convert.ToInt32(result) : 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to fetch stock for {ProductCode}/{BatchNo}", productCode, batchNo);
                return 0;
            }
        }
    }
}