# services/normalization_service.py
import re

class NormalizationService:

    @staticmethod
    def normalize_label(text: str) -> str:
        """
        Standardizes pharmaceutical keywords to tolerate layout misreadings and common OCR errors.
        """
        t = text.upper().strip()
        if any(k in t for k in ["BATCH", "8ATCH", "BATCIH", "B.NO", "B NO", "B-NO"]):
            return "BATCH"
        if any(k in t for k in ["LOT NO", "LOT:", "LOT"]):
            return "LOT"
        if any(k in t for k in ["MFG DATE", "MFG.", "MFG:", "MFD", "MANUFACTURED"]):
            return "MFG"
        if any(k in t for k in ["EXP DATE", "EXPIRY", "EXP", "EXF", "EXPY", "USE BEFORE"]):
            return "EXPIRY"
        if any(k in t for k in ["M.R.P", "MRP", "MR.P", "MRF"]):
            return "MRP"
        return t

    @staticmethod
    def context_numeric_clean(text: str) -> str:
        """
        Performs context-aware substitutions of common alphabetical/numerical visual mixups
        only across candidate segments requiring numeric formats.
        """
        replacements = {
            'O': '0', 'o': '0',
            'I': '1', 'l': '1', '|': '1',
            'S': '5', 's': '5',
            'Z': '2', 'z': '2',
            'B': '8'
        }
        cleaned = [replacements.get(char, char) for char in text]
        return "".join(cleaned)