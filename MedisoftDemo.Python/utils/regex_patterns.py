# utils/regex_patterns.py
import re

# Precision-tuned non-greedy regex patterns for pharmaceutical data extraction
DATE_PATTERN = re.compile(
    r'(?:\d{2}[/\-]\d{2}[/\-]\d{4})|'  # DD/MM/YYYY or DD-MM-YYYY
    r'(?:\d{2}[/\-]\d{4})|'            # MM/YYYY or MM-YYYY
    r'(?:\d{2}[/\-]\d{2})'              # MM/YY
)

MRP_PATTERN = re.compile(r'\d+(?:\.\d{2})?')

BATCH_PATTERN = re.compile(r'[A-Za-z0-9\-_/]{3,30}')