using System.IO;
using System.Threading.Tasks;

namespace MedisoftDemo.Services
{
    public interface IOcrService
    {
        /// <summary>
        /// Transmits a raw file stream to the Python API and extracts the designated medicine text blocks.
        /// </summary>
        Task<(string ImageBase64, string Batch, string MfgDate, string ExpDate, decimal Mrp, double Confidence)> ExtractTextAsync(Stream stream, string fileName);
    }
}