using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using MedisoftDemo.Shared;

// Fix for CS0104: Alias OpenXML Table to avoid conflict with MudBlazor
using OpenXmlTable = DocumentFormat.OpenXml.Wordprocessing.Table;

namespace MedisoftDemo.Services
{
    public class SummaryParserService
    {
        private readonly ILogger<SummaryParserService> _logger;

        public SummaryParserService(ILogger<SummaryParserService> logger)
        {
            _logger = logger;
        }

        public async Task<List<DispatchSummaryItem>> ParseFileAsync(string filePath)
        {
            if (!File.Exists(filePath))
            {
                _logger.LogWarning("File does not exist at path: {Path}", filePath);
                return new List<DispatchSummaryItem>();
            }

            var extension = Path.GetExtension(filePath).ToLower();
            return extension switch
            {
                ".docx" => await ParseDocxAsync(filePath),
                ".pdf" => await ParsePdfAsync(filePath),
                _ => throw new NotSupportedException($"File type {extension} not supported.")
            };
        }

        private Task<List<DispatchSummaryItem>> ParseDocxAsync(string filePath)
        {
            var items = new List<DispatchSummaryItem>();
            using var doc = WordprocessingDocument.Open(filePath, false);

            var body = doc.MainDocumentPart?.Document.Body;
            if (body == null) return Task.FromResult(items);

            var tables = body.Elements<OpenXmlTable>();
            _logger.LogInformation("Found {TableCount} tables in the document.", tables.Count());

            foreach (var table in tables)
            {
                var rows = table.Elements<DocumentFormat.OpenXml.Wordprocessing.TableRow>().Skip(1); // Skip header
                int rowCounter = 0;
                foreach (var row in rows)
                {
                    rowCounter++;
                    var cells = row.Elements<DocumentFormat.OpenXml.Wordprocessing.TableCell>()
                                          .Select(c => c.InnerText.Trim())
                                          .ToList();

                    _logger.LogInformation("Row {RowCount}: Found {CellCount} columns. Data: [{Data}]",
                        rowCounter, cells.Count, string.Join(", ", cells));

                    if (cells.Count >= 6)
                    {
                        decimal mrp = 0;
                        var mrpMatch = Regex.Match(cells[4], @"\d+(\.\d+)?");
                        if (mrpMatch.Success)
                        {
                            decimal.TryParse(mrpMatch.Value, out mrp);
                        }

                        items.Add(new DispatchSummaryItem
                        {
                            MedicineName = cells[0],
                            Batch = cells[1],
                            MfgDate = cells[2], // 🟢 CAPTURE MFG DATE HERE
                            Expiry = cells[3],
                            Mrp = mrp,
                            RequiredQty = int.TryParse(cells[5], out var q) ? q : 0
                        });
                    }
                }
            }
            return Task.FromResult(items);
        }

        private Task<List<DispatchSummaryItem>> ParsePdfAsync(string filePath)
        {
            var items = new List<DispatchSummaryItem>();
            using var pdf = PdfDocument.Open(filePath);

            if (pdf == null)
            {
                _logger.LogWarning("PDF file is null or corrupted: {File}", filePath);
                return Task.FromResult(items);
            }

            foreach (var page in pdf.GetPages())
            {
                var text = page.Text;
                var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines)
                {
                    var parts = Regex.Split(line.Trim(), @"\s+");
                    if (parts.Length >= 6)
                    {
                        decimal mrp = 0;
                        var mrpMatch = Regex.Match(parts[4], @"\d+(\.\d+)?");
                        if (mrpMatch.Success) decimal.TryParse(mrpMatch.Value, out mrp);

                        items.Add(new DispatchSummaryItem
                        {
                            MedicineName = parts[0],
                            Batch = parts[1],
                            Expiry = parts[3],
                            Mrp = mrp,
                            RequiredQty = int.TryParse(parts[5], out var q) ? q : 0
                        });
                    }
                }
            }
            return Task.FromResult(items);
        }
    }
}