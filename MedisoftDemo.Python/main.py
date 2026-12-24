# main.py
from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware
from concurrent.futures import ProcessPoolExecutor
import multiprocessing
import logging

from api.routes import router
from services.cache_service import ImageCache
from services.ocr_service import OCRService
from config import CACHE_MAX_SIZE

logger = logging.getLogger("medisoft")

app = FastAPI(
    title="Medisoft OCR API",
    version="1.0.0",
    description="Medicine OCR Service"
)

app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

# ---------- LIFECYCLE: INIT SHARED RESOURCES ----------
@app.on_event("startup")
def startup():
    # Initialize the ProcessPoolExecutor (3 workers for 3 parallel variants)
    # 'spawn' ensures stability on Windows
    executor = ProcessPoolExecutor(max_workers=3, mp_context=multiprocessing.get_context("spawn"))
    
    # Initialize the Cache
    cache = ImageCache(max_size=CACHE_MAX_SIZE)
    
    # Create the OCRService instance
    service = OCRService(cache=cache, process_pool=executor)
    
    # Store in app.state for routes to access via request.app.state
    app.state.executor = executor
    app.state.cache = cache
    app.state.ocr_service = service

    # Also assign to the module-level variable in services.ocr_service
    # This ensures that any direct imports of ocr_service from that module work.
    import services.ocr_service
    services.ocr_service.ocr_service = service

# main.py - Update this section at the bottom
@app.on_event("shutdown")
def shutdown():
    if hasattr(app.state, 'executor'):
        # Force shutdown of the executor without waiting for workers to finish
        app.state.executor.shutdown(wait=False, cancel_futures=True)
        logger.info("ProcessPoolExecutor forcibly shut down.")

# ---------- ROUTER ----------
app.include_router(router)

@app.get("/")
def root():
    return {
        "status": "running",
        "service": "Medisoft OCR API",
        "version": "1.0.0"
    }

@app.get("/health")
def health():
    return {
        "status": "healthy"
    }