# api/routes.py
import os
import tempfile
import logging
from fastapi import APIRouter, UploadFile, File, HTTPException
from models.dto import OCRResponse
from services.ocr_service import ocr_service

logger = logging.getLogger("routes")
router = APIRouter()

@router.post(
    "/scan",
    response_model=OCRResponse
)
async def scan_image(
    image: UploadFile = File(...)
):
    if image.content_type is None or not image.content_type.startswith("image/"):
        raise HTTPException(
            status_code=400,
            detail="Invalid image. The uploaded file must be a valid image."
        )

    file_ext = os.path.splitext(image.filename)[1] if image.filename else ".png"
    if not file_ext:
        file_ext = ".png"

    fd, temp_input_path = tempfile.mkstemp(suffix=file_ext)

    try:
        with os.fdopen(fd, 'wb') as tmp:
            content = await image.read()
            tmp.write(content)

        # Run multi-pass parser and retrieve validated fields mapping structure
        raw_ocr_text, parsed_fields, confidence_score = ocr_service.extract_text_and_fields(temp_input_path)

        return OCRResponse(
            success=True,
            message=raw_ocr_text,
            batch=parsed_fields["batch"],
            mfg=parsed_fields["mfg"],
            expiry=parsed_fields["expiry"],
            mrp=parsed_fields["mrp"],
            confidence=confidence_score
        )

    except Exception as e:
        logger.exception("Failed to completely scan or parse medicine packaging file.")
        raise HTTPException(
            status_code=500,
            detail=f"Internal OCR Parsing Error: {str(e)}"
        )

    finally:
        if os.path.exists(temp_input_path):
            os.remove(temp_input_path)