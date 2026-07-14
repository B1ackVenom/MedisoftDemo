# models/dto.py
from pydantic import BaseModel

class OCRResponse(BaseModel):
    success: bool
    message: str
    batch: str
    mfg: str
    expiry: str
    mrp: str
    confidence: float