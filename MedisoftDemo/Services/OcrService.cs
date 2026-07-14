// Services/OcrService.cs
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MedisoftDemo.Services
{
    public class OcrService : IOcrService
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private readonly ILogger<OcrService> _logger;

        public OcrService(HttpClient httpClient, IConfiguration configuration, ILogger<OcrService> _logger)
        {
            _httpClient = httpClient;
            _configuration = configuration;
            this._logger = _logger;
        }

        public async Task<(string ImageBase64, string Batch, string MfgDate, string ExpDate, decimal Mrp, double Confidence)> ExtractTextAsync(Stream stream, string fileName)
        {
            try
            {
                if (stream.CanSeek)
                {
                    stream.Position = 0;
                }

                using var content = new MultipartFormDataContent();
                using var streamContent = new StreamContent(stream);

                string ext = Path.GetExtension(fileName)?.ToLower() ?? "";
                string mimeType = ext switch
                {
                    ".jpg" => "image/jpeg",
                    ".jpeg" => "image/jpeg",
                    ".png" => "image/png",
                    ".bmp" => "image/bmp",
                    ".webp" => "image/webp",
                    _ => "application/octet-stream"
                };

                streamContent.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
                content.Add(streamContent, "image", fileName);

                string baseUrl = _configuration["OcrApi:BaseUrl"] ?? "http://127.0.0.1:8000";
                string targetUrl = $"{baseUrl.TrimEnd('/')}/scan";

                _logger.LogInformation("Sending HTTP POST request to OCR endpoint URL: {TargetUrl}", targetUrl);
                var response = await _httpClient.PostAsync(targetUrl, content);
                response.EnsureSuccessStatusCode();

                string jsonString = await response.Content.ReadAsStringAsync();
                using JsonDocument doc = JsonDocument.Parse(jsonString);
                JsonElement root = doc.RootElement;

                string imageBase64 = root.TryGetProperty("processed_image", out var imgEl) ? imgEl.GetString() ?? "" : "";
                string batch = root.TryGetProperty("batch", out var batEl) ? batEl.GetString() ?? "N/A" : "N/A";
                string mfgDate = root.TryGetProperty("mfg", out var mfgEl) ? mfgEl.GetString() ?? "N/A" : "N/A";
                string expDate = root.TryGetProperty("expiry", out var expEl) ? expEl.GetString() ?? "N/A" : "N/A";

                decimal mrp = 0.00m;
                if (root.TryGetProperty("mrp", out var mrpEl))
                {
                    if (mrpEl.ValueKind == JsonValueKind.Number)
                    {
                        mrp = mrpEl.GetDecimal();
                    }
                    else if (mrpEl.ValueKind == JsonValueKind.String && decimal.TryParse(mrpEl.GetString(), out decimal parsedMrp))
                    {
                        mrp = parsedMrp;
                    }
                }

                double confidence = root.TryGetProperty("confidence", out var confEl) ? confEl.GetDouble() : 0.0;

                return (imageBase64, batch, mfgDate, expDate, mrp, confidence);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An aggregation loop failure occurred inside OcrService communication layer.");
                throw;
            }
        }
    }
}