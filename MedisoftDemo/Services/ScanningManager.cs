// Services/ScanningManager.cs
using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using MedisoftDemo.Data;
using MedisoftDemo.Services; // Added for DispatchVerificationService
using Microsoft.Extensions.Logging;

namespace MedisoftDemo.Services
{
    public class ScanningManager
    {
        private readonly IOcrService _ocrService;
        private readonly IMedicineRepository _repository;
        private readonly UIStateService _stateService;
        private readonly ILogger<ScanningManager> _logger;
        private readonly DispatchVerificationService _dispatchVerification;

        public ScanningManager(
            IOcrService ocrService,
            IMedicineRepository repository,
            UIStateService stateService,
            ILogger<ScanningManager> logger,
            DispatchVerificationService dispatchVerification)
        {
            _ocrService = ocrService;
            _repository = repository;
            _stateService = stateService;
            _logger = logger;
            _dispatchVerification = dispatchVerification;
        }

        public async Task ProcessImageStreamAsync(Stream imageStream, string fileName)
        {
            var stopwatch = Stopwatch.StartNew();
            _logger.LogInformation("Pipeline Started");

            try
            {
                _logger.LogInformation("OCR Started");
                var ocr = await _ocrService.ExtractTextAsync(imageStream, fileName);
                _logger.LogInformation("OCR Completed");

                string medicineName = "UNKNOWN PRODUCT";
                string productCode = "N/A";
                string status = "UNKNOWN_PRODUCT";
                bool shouldInsertRecord = true;
                bool scanAccepted = false; // 🟢 NEW: Track if DispatchVerification accepted the scan

                // Validation Phase
                if (string.IsNullOrWhiteSpace(ocr.Batch) || ocr.Batch == "N/A" || ocr.Batch == "ERROR" ||
                    string.IsNullOrWhiteSpace(ocr.ExpDate) || ocr.ExpDate == "N/A" || ocr.ExpDate == "ERROR")
                {
                    _logger.LogWarning("Validation failed for extracted metadata parameters. Skipping database index search queries.");
                    status = "OCR_FAILED";
                    medicineName = "OCR FAILED";
                    _stateService.OpenWarning("OCR FAILED", "Unable to identify medicine.\nPlease capture a clearer image.", "error");
                }
                else
                {
                    _logger.LogInformation("Repository Started");
                    var result = await _repository.GetProductByOcrDataAsync(ocr.Batch, ocr.Mrp, ocr.ExpDate);
                    _logger.LogInformation("Repository Completed");

                    status = result.Status.ToString();

                    switch (result.Status)
                    {
                        case VerificationStatus.MATCHED:
                            medicineName = result.Matches[0].ProductName ?? "UNKNOWN PRODUCT";
                            productCode = result.Matches[0].ProductCode ?? "N/A";

                            // 🟢 CHANGE: Capture the result of the verification
                            scanAccepted = await _dispatchVerification.ProcessScanAsync(medicineName, ocr.Batch, ocr.Mrp, productCode);
                            break;

                        case VerificationStatus.MULTIPLE_MATCHES:
                            var selected = await _stateService.OpenSelection(result.Matches);
                            if (selected != null)
                            {
                                medicineName = selected.ProductName ?? "UNKNOWN PRODUCT";
                                productCode = selected.ProductCode ?? "N/A";
                                status = VerificationStatus.MATCHED.ToString();
                            }
                            else
                            {
                                shouldInsertRecord = false;
                            }
                            break;

                        case VerificationStatus.UNKNOWN_PRODUCT:
                            medicineName = "UNKNOWN PRODUCT";
                            productCode = "N/A";
                            _stateService.OpenWarning("UNKNOWN PRODUCT", result.Reason, "warning");
                            break;

                        case VerificationStatus.MEDICINE_REJECTED:
                            medicineName = "MEDICINE REJECTED";
                            productCode = "N/A";
                            _stateService.OpenWarning("MEDICINE REJECTED", result.Reason, "error");
                            break;

                        case VerificationStatus.EXPIRED_PRODUCT:
                            medicineName = "EXPIRED PRODUCT";
                            productCode = "N/A";
                            _stateService.OpenWarning("EXPIRED PRODUCT", result.Reason, "danger");
                            break;
                    }
                }

                // 🟢 FIX: Only add to scan history if it was accepted, or if it wasn't a MATCHED verification scenario
                if (shouldInsertRecord)
                {
                    // If it was a MATCHED scan and the verification service rejected it, DO NOT add to history.
                    if (status == VerificationStatus.MATCHED.ToString() && !scanAccepted)
                    {
                        _logger.LogInformation("History entry skipped: Verification service rejected this scan.");
                        shouldInsertRecord = false;
                    }

                    // If we still should insert it, add the record
                    if (shouldInsertRecord)
                    {
                        string formattingTime = DateTime.Now.ToString("hh:mm tt");

                        _stateService.AddScanRecord((
                            ImageBase64: ocr.ImageBase64,
                            MedicineName: medicineName,
                            Batch: ocr.Batch,
                            MfgDate: ocr.MfgDate,
                            ExpiryDate: ocr.ExpDate,
                            Mrp: ocr.Mrp,
                            ProductCode: productCode,
                            Status: status,
                            Confidence: ocr.Confidence,
                            Time: formattingTime
                        ));
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Errors encountered while processing execution sequence lifecycle blocks.");

                _stateService.AddScanRecord((
                    ImageBase64: "",
                    MedicineName: "PROCESSING ERROR",
                    Batch: "ERROR",
                    MfgDate: "ERROR",
                    ExpiryDate: "ERROR",
                    Mrp: 0.00m,
                    ProductCode: "ERROR",
                    Status: "OCR_FAILED",
                    Confidence: 0.0,
                    Time: DateTime.Now.ToString("hh:mm tt")
                ));
            }
            finally
            {
                stopwatch.Stop();
                _logger.LogInformation("Pipeline Completed");
                _logger.LogInformation("Elapsed Time: {ElapsedMilliseconds} ms", stopwatch.ElapsedMilliseconds);
            }
        }
    }
}