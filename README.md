# MedisoftOCR

[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Blazor](https://img.shields.io/badge/Blazor-Server-512BD4?logo=blazor&logoColor=white)](https://dotnet.microsoft.com/apps/aspnet/web-apps/blazor)
[![Python](https://img.shields.io/badge/Python-FastAPI-3776AB?logo=python&logoColor=white)](https://fastapi.tiangolo.com/)
[![PaddleOCR](https://img.shields.io/badge/PaddleOCR-3.7-14B6A7)](https://github.com/PaddlePaddle/PaddleOCR)
[![SQL Server](https://img.shields.io/badge/Microsoft-SQL%20Server-CC2927?logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/sql-server)

**MedisoftOCR** is an end-to-end medicine verification and dispatch system built for high-risk warehouse workflows. It combines a Blazor Server interface, a GPU-capable Python OCR microservice, and Microsoft SQL Server to extract packaging data, validate medicine records, prevent unsafe dispatches, and maintain an operational audit trail.

> The project is designed as a **practical warehouse prototype**: image capture is followed by OCR extraction, database validation, stock verification, two-phase dispatch confirmation, and scan history logging.

## Why this project matters

Manual medicine verification is slow and vulnerable to wrong-batch dispatch, expired stock, inventory mismatches, and transcription errors. MedisoftOCR reduces that risk by turning a medicine label into a structured, validated dispatch decision.

Typical interview explanation:

> “I built a full-stack system that captures a medicine package, extracts batch, manufacturing date, expiry date, and MRP, validates it against SQL Server inventory, and only increments the dispatch tray after the complete verification succeeds.”

## Key capabilities

- **Live camera capture** through the browser's `getUserMedia` API with 1920 × 1080 PNG capture
- **Image upload** for previously captured medicine labels
- **OCR preprocessing** with grayscale conversion, CLAHE, median filtering, and adaptive thresholding
- **PaddleOCR extraction** for batch number, manufacturing date, expiry date, and MRP
- **Fast-and-fallback OCR pipeline** that exits early on strong candidates and runs four preprocessing variants in parallel only when necessary
- **SQL Server validation** against product master and physical stock records
- **Expiry and MRP verification** with deterministic rejection reasons
- **Dispatch session tracking** against a DOCX or PDF summary
- **Two-phase commitment** that updates counters in memory first and defers stock deduction until final dispatch confirmation
- **Duplicate and over-scan protection** for safer warehouse operations
- **Real-time Blazor UI** with MudBlazor dialogs, status panels, warnings, and scan history

## Verification flow

```mermaid
flowchart LR
    A[Operator] --> B[Blazor UI]
    B --> C{Camera or Upload}
    C --> D[Image Stream]
    D --> E[FastAPI OCR Service]
    E --> F[OpenCV Preprocessing]
    F --> G[PaddleOCR]
    G --> H[Field Extraction]
    H --> I[.NET Validation Layer]
    I --> J[(SQL Server)]
    J --> K{Batch, MRP, Expiry, Stock}
    K -->|Valid| L[Dispatch Candidate]
    K -->|Invalid| M[Warning and Rejection]
    L --> N[Confirm and Deduct Stock]
    N --> O[Immutable Dispatch Record]
```

## Architecture

The solution is split into two independent runtime components:

| Component | Responsibility |
|---|---|
| **MedisoftDemo** (`.NET 10 / Blazor Server`) | Dashboard UI, camera/upload orchestration, SQL repositories, dispatch sessions, and validation workflow |
| **MedisoftDemo.Python** (`FastAPI`) | Image preprocessing, OCR inference, field extraction, normalization, caching, and parallel variant execution |

The .NET application sends an image as multipart form data to `POST /scan`. The Python service returns the extracted batch, manufacturing date, expiry date, MRP, raw OCR text, and confidence. The Blazor application then validates those values through `IMedicineRepository` and `DispatchVerificationService`.

## Technology stack

| Area | Technology |
|---|---|
| Frontend | Blazor Server, MudBlazor, Razor Components |
| .NET backend | ASP.NET Core, dependency injection, ADO.NET, `Microsoft.Data.SqlClient` |
| OCR API | Python, FastAPI, Uvicorn |
| OCR and vision | PaddleOCR, OpenCV, NumPy |
| Database | Microsoft SQL Server |
| Dispatch imports | DOCX/OpenXML and PDF/PdfPig |
| Camera | Browser MediaDevices API / `getUserMedia` |

## OCR extraction strategy

The OCR pipeline is optimized for both typical labels and difficult packaging:

1. Resize images to a safe processing range while preserving important detail.
2. Convert the image to grayscale.
3. Run the original grayscale variant first.
4. Calculate a pharmaceutical confidence score from recognized labels, dates, MRP values, and OCR confidence.
5. Exit early when the score exceeds the configured threshold and all fields are present.
6. Otherwise, process CLAHE, dot-matrix, and adaptive-threshold variants in separate processes.
7. Compare all candidates and select the strongest result.
8. Cache recent image results in memory to reduce repeated inference cost.

Extracted fields use position-aware label boundaries and domain-specific regexes to reduce batch/MRP/expiry leakage and common OCR character confusion.

## Database contract

MedisoftOCR expects three warehouse concepts:

| Entity | Purpose |
|---|---|
| `ProductMaster` | Canonical product code and medicine name |
| `PhysicalStock` | Batch, expiry, MRP, old MRP, product code, and available quantity |
| `DispatchLog` | Audit record of verified dispatch attempts |

The repository implementation validates in this order:

1. Batch exists in `PhysicalStock`.
2. OCR MRP matches current or previous MRP.
3. OCR expiry matches the inventory expiry.
4. The product has not expired.
5. Product and stock requirements match the active dispatch tray.

`DispatchLog` support is represented in the domain workflow and should be backed by the matching schema before production use.

## Repository structure

```text
MedisoftDemo/
├── Components/
│   ├── Pages/             # Dashboard route
│   └── UI/                # MudBlazor dialogs, panels, tables, and toolbar
├── Data/                  # SQL repository and verification contracts
├── Services/
│   ├── OcrService.cs      # HTTP bridge to FastAPI
│   ├── ScanningManager.cs # Complete scan orchestration
│   ├── Dispatch...        # Dispatch state and stock verification
│   └── SummaryParser...   # DOCX/PDF dispatch summary parsing
├── Shared/                # Dispatch records and progress models
└── wwwroot/               # Static assets

MedisoftDemo.Python/
├── api/routes.py          # Upload and /scan endpoints
├── services/
│   ├── ocr_service.py     # Fast and parallel OCR pipeline
│   ├── extraction_service.py
│   └── normalization_service.py
├── utils/                 # OpenCV variants and regex patterns
└── models/dto.py          # OCR response model
```

## Prerequisites

- Windows 10/11 for the intended local deployment
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Python 3.10 or 3.11
- Microsoft SQL Server
- SQL Server authentication credentials or Windows credentials compatible with the application
- A webcam or browser-compatible camera
- HTTPS or `localhost` for browser camera access
- Optional GPU: NVIDIA GPU with a supported PaddlePaddle/PaddleOCR environment

## Local setup

### 1. Clone the repository

```bash
git clone https://github.com/B1ackVenom/MedisoftDemo.git
cd MedisoftDemo
```

### 2. Configure SQL Server

Create the required `ProductMaster`, `PhysicalStock`, and dispatch-related tables in SQL Server, then supply the connection string through **user secrets** or an environment variable. Never commit a real password.

For local .NET development:

```bash
cd MedisoftDemo
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=YOUR_SERVER;Database=YOUR_DATABASE;User Id=YOUR_USER;Password=YOUR_PASSWORD;TrustServerCertificate=True;"
dotnet user-secrets set "OcrApi:BaseUrl" "http://127.0.0.1:8000"
```

For deployment, the equivalent environment variables are:

```text
ConnectionStrings__DefaultConnection
OcrApi__BaseUrl
Dispatch__SummaryFile
```

### 3. Start the Python OCR service

```bash
cd MedisoftDemo.Python
python -m venv .venv

# Windows
.venv\Scripts\activate

python -m pip install --upgrade pip
python -m pip install -r requirements.txt
uvicorn main:app --host 127.0.0.1 --port 8000 --reload
```

The API will be available at `http://127.0.0.1:8000`.

Health check:

```bash
curl http://127.0.0.1:8000/health
```

Main endpoint:

```text
POST /scan
Content-Type: multipart/form-data
Field: image
```

### 4. Start the Blazor application

Open a second terminal:

```bash
cd MedisoftDemo
dotnet restore
dotnet run
```

Open the HTTPS or HTTP URL reported by `dotnet run`, then allow camera access when prompted.

## Dispatch summary setup

Place a DOCX or PDF dispatch summary under:

```text
MedisoftDemo/DispatchSummaries/
```

The application defaults to `warehouse_dispatch_summary.docx`. Override it with:

- `Dispatch:SummaryFile` in user secrets, or
- `Dispatch__SummaryFile` as an environment variable

DOCX summaries are read from table rows with these columns:

```text
Medicine Name | Batch | Manufacturing Date | Expiry | MRP | Required Quantity
```

## API contract

### `POST /scan`

Multipart request field:

```text
image=<JPEG/PNG/BMP/WEBP file>
```

Example response:

```json
{
  "success": true,
  "message": "Batch No. ... MFG ... EXP ... MRP ...",
  "batch": "AB12345",
  "mfg": "05/2025",
  "expiry": "04/2027",
  "mrp": "125.00",
  "confidence": 0.96
}
```

## Operational safeguards

- Valid dispatch candidates are checked against batch, MRP, expiry, and available quantity.
- Expired products are rejected.
- Unknown batches are reported rather than assumed valid.
- Duplicate package scans are blocked by fingerprint state.
- Stock deduction is only finalized after the active dispatch tray is complete.
- Over-scan and stock-shortage conditions display warning dialogs.
- Invalid OCR and processing failures are recorded as processing errors.

## Project status

The project implements the complete prototype workflow described in the internship report:

- [x] Blazor MudBlazor dashboard
- [x] Browser camera capture and image upload
- [x] FastAPI OCR microservice
- [x] OpenCV preprocessing
- [x] PaddleOCR field extraction
- [x] SQL Server product and physical-stock validation
- [x] Dispatch tray verification
- [x] Warning dialogs and scan history
- [x] DOCX/PDF dispatch-summary parsing
- [ ] Automated tests
- [ ] Persistent dispatch-log schema in this repository
- [ ] Fine-tuned OCR model for a specific pharmaceutical dataset
- [ ] Containerized deployment

## Limitations

- OCR quality depends on lighting, label condition, focus, and camera hardware.
- The current field logic is primarily designed for English labels and standard date layouts.
- The first machine run may download PaddleOCR model assets.
- The stock and product schema must match the repository queries.
- Live warehouse deployment should add authentication, role-based authorization, HTTPS, audit logging, secrets management, and database migrations.

## Interview highlights

- Designed a modular **microservice architecture** connecting a Blazor frontend to an independent Python OCR API.
- Implemented **parallel image-variant inference** to balance OCR accuracy and response time.
- Built **domain-aware normalization** for batch codes, dates, MRP, and OCR character confusion.
- Used **raw ADO.NET** and parameterized SQL queries for deterministic stock validation.
- Designed a **two-phase dispatch commit** to prevent incorrect or premature inventory deductions.
- Integrated camera, upload, warning, selection, dispatch, and history workflows in a real-time server-rendered UI.

## Resume-ready summary

> Developed MedisoftOCR, a full-stack medicine verification and dispatch system using .NET 10, Blazor Server, MudBlazor, Python FastAPI, PaddleOCR, OpenCV, and Microsoft SQL Server. Built a parallel OCR pipeline, domain-specific field extraction, real-time database validation, stock shortage detection, and a two-phase dispatch workflow with an immutable scan-history experience.

## Author

**Shreyas Patil**

B.Tech Computer Science and Engineering (Cyber Security)
D. Y. Patil International University

## License

No license has been declared for this repository. Add a license before reuse or distribution.
