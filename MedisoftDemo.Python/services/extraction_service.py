# services/extraction_service.py
import re
import numpy as np
from utils.regex_patterns import DATE_PATTERN, MRP_PATTERN, BATCH_PATTERN
from services.normalization_service import NormalizationService

class ExtractionService:

    @staticmethod
    def extract_fields(structured_data: list[dict]) -> dict:
        """
        Position-aware extraction engine that treats pharmaceutical labels as hard delimiters
        and extracts values strictly between intervals to prevent greedy character leakage.
        """
        extracted = {"batch": "", "mfg": "", "expiry": "", "mrp": ""}
        if not structured_data:
            return extracted

        # Join text fields to reconstruct the linear reading layout sequence
        full_text = " ".join([item["text"] for item in structured_data])
        full_text_lower = full_text.lower()

        # Define comprehensive label specifications for position tracking
        label_specs = [
            ("batch no", "BATCH"), ("batch", "BATCH"), ("8batch", "BATCH"),
            ("batcih", "BATCH"), ("batcn", "BATCH"), ("b.no.", "BATCH"),
            ("b.no", "BATCH"), ("b no", "BATCH"), ("b-no", "BATCH"),
            ("lot no", "BATCH"), ("lot:", "BATCH"), ("lot.", "BATCH"), ("lot", "BATCH"),
            
            ("mfg date", "MFG"), ("mfg.", "MFG"), ("mfg:", "MFG"),
            ("mfg", "MFG"), ("mfd", "MFG"), ("manufactured", "MFG"),
            
            ("expiry date", "EXPIRY"), ("exp date", "EXPIRY"), ("expiryy", "EXPIRY"),
            ("expiry", "EXPIRY"), ("exp.", "EXPIRY"), ("exp:", "EXPIRY"),
            ("exp", "EXPIRY"), ("exf", "EXPIRY"), ("expy", "EXPIRY"), ("use before", "EXPIRY"),
            
            ("m.r.p.", "MRP"), ("m.r.p", "MRP"), ("m.rp", "MRP"),
            ("mr.p", "MRP"), ("mrp", "MRP"), ("mrf", "MRP"), ("\u20b9", "MRP"),
            ("rs.", "MRP"), ("rs", "MRP"),
            
            ("per", "END_DELIM"), ("caps", "END_DELIM"), ("tablets", "END_DELIM"),
            ("tabs", "END_DELIM"), ("ml", "END_DELIM"), ("bottle", "END_DELIM"),
            ("strip", "END_DELIM"), ("incl", "END_DELIM"), ("of", "END_DELIM"), ("gst", "END_DELIM")
        ]

        # Scan text to find every label and its absolute position boundary
        detected_labels = []
        for kw, ltype in label_specs:
            start_pos = 0
            while True:
                pos = full_text_lower.find(kw, start_pos)
                if pos == -1:
                    break
                detected_labels.append({
                    "start": pos,
                    "end": pos + len(kw),
                    "type": ltype,
                    "text": kw
                })
                start_pos = pos + 1

        # Resolve overlaps by keeping the longest keyword match
        detected_labels.sort(key=lambda x: (x["start"], -(x["end"] - x["start"])))
        filtered_labels = []
        for label in detected_labels:
            is_subset = False
            for accepted in filtered_labels:
                if label["start"] >= accepted["start"] and label["end"] <= accepted["end"]:
                    is_subset = True
                    break
            if not is_subset:
                filtered_labels.append(label)

        # Sort the finalized hard delimiters chronologically by position
        filtered_labels.sort(key=lambda x: x["start"])

        # Extract textual segments located between ordered label intervals
        for idx, current_label in enumerate(filtered_labels):
            start_segment = current_label["end"]
            end_segment = filtered_labels[idx + 1]["start"] if idx + 1 < len(filtered_labels) else len(full_text)
            
            segment_text = full_text[start_segment:end_segment]
            label_type = current_label["type"]

            if label_type == "BATCH" and not extracted["batch"]:
                # Clean Batch values safely stopping before downstream keywords
                for kw in ["mfg", "exp", "mrp", "lot"]:
                    k_idx = segment_text.lower().find(kw)
                    if k_idx != -1:
                        segment_text = segment_text[:k_idx]
                cleaned = segment_text.replace(":", "").replace(".", "").strip()
                
                # Remove leading extraneous symbols before validating payload bounds
                allowed_chars = set("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_/")
                start_valid = 0
                while start_valid < len(cleaned) and cleaned[start_valid] not in allowed_chars:
                    start_valid += 1
                cleaned = cleaned[start_valid:]
                
                match = BATCH_PATTERN.search(cleaned)
                if match:
                    extracted["batch"] = match.group(0)

            elif label_type == "MFG" and not extracted["mfg"]:
                cleaned = NormalizationService.context_numeric_clean(segment_text).replace(" ", "")
                match = DATE_PATTERN.search(cleaned)
                if match:
                    extracted["mfg"] = match.group(0)

            elif label_type == "EXPIRY" and not extracted["expiry"]:
                cleaned = NormalizationService.context_numeric_clean(segment_text).replace(" ", "")
                match = DATE_PATTERN.search(cleaned)
                if match:
                    extracted["expiry"] = match.group(0)

            elif label_type == "MRP" and not extracted["mrp"]:
                # Stop immediately prior to processing metric end definitions
                for kw in ["per", "caps", "tablets", "tabs", "ml", "bottle", "strip", "incl", "of", "gst"]:
                    k_idx = segment_text.lower().find(kw)
                    if k_idx != -1:
                        segment_text = segment_text[:k_idx]
                for symbol in ["\u20b9", "rs", "rs.", " "]:
                    segment_text = segment_text.lower().replace(symbol, "")
                cleaned = NormalizationService.context_numeric_clean(segment_text)
                match = MRP_PATTERN.search(cleaned)
                if match:
                    mrp_val = match.group(0)
                    if "." not in mrp_val:
                        mrp_val = f"{mrp_val}.00"
                    extracted["mrp"] = mrp_val

        # Global layout fallback rules when specific label intervals are absent
        all_text_numeric = NormalizationService.context_numeric_clean(full_text)
        if not extracted["mfg"]:
            dates = DATE_PATTERN.findall(all_text_numeric)
            if dates:
                extracted["mfg"] = dates[0]
        if not extracted["expiry"]:
            dates = DATE_PATTERN.findall(all_text_numeric)
            if len(dates) > 1:
                extracted["expiry"] = dates[1]
            elif dates and not extracted["mfg"]:
                extracted["expiry"] = dates[0]

        return extracted