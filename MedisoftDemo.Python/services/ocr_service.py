# services/ocr_service.py
import os

# Disable oneDNN/MKLDNN execution to completely prevent PIR static graph conversion crashes on CPU paths
os.environ["PADDLE_PDX_ENABLE_MKLDNN_BYDEFAULT"] = "0"
os.environ["FLAGS_use_mkldnn"] = "0"

import cv2
import tempfile
import logging
import time
import numpy as np
from paddleocr import PaddleOCR
from utils.image_helper import ImageHelper
from services.extraction_service import ExtractionService

logger = logging.getLogger("ocr_service")

class OCRService:

    def __init__(self):
        # Initialize the official PaddleOCR engine exactly once to preserve system memory and avoid reload lag
        self.ocr = PaddleOCR(
            use_doc_orientation_classify=False,
            use_doc_unwarping=False,
            use_textline_orientation=False,
            lang="en"
        )
        # Score cutoff for high-confidence early exit optimization to bypass subsequent expensive variants
        self.early_exit_threshold = 350.0

    def calculate_pharma_score(self, structured_data: list[dict]) -> tuple[float, float]:
        """
        Calculates a pharmaceutical-aware domain score for the extracted text lines.
        Prioritizes manufacturing indicators over standard document confidence metrics.
        """
        if not structured_data:
            return 0.0, 0.0

        full_text_lower = " ".join([item["text"].lower() for item in structured_data])
        score = 0.0

        # Primary Block Tracking Keywords
        if "batch no" in full_text_lower:
            score += 100.0
        elif "batch" in full_text_lower:
            score += 100.0

        if "b.no" in full_text_lower:
            score += 90.0
        if "lot" in full_text_lower:
            score += 90.0

        if "mfg" in full_text_lower:
            score += 80.0
        if "mfd" in full_text_lower:
            score += 80.0

        if "expiry" in full_text_lower:
            score += 80.0
        elif "exp" in full_text_lower:
            score += 80.0

        if "mrp" in full_text_lower:
            score += 70.0
        if "₹" in full_text_lower:
            score += 70.0
        if "rs" in full_text_lower:
            score += 70.0

        # Pattern Verification Rules using raw searching
        import re
        date_patterns = re.findall(r'\b\d{2}[/\-]\d{2,4}\b', full_text_lower)
        if date_patterns:
            score += 40.0 * min(len(date_patterns), 3)

        price_patterns = re.findall(r'\b\d+\.\d{2}\b', full_text_lower)
        if price_patterns:
            score += 40.0 * min(len(price_patterns), 2)

        # Penalties to eliminate variations capturing general labels or legal warnings
        if any(w in full_text_lower for w in ["warning", "prescription", "physician"]):
            score -= 40.0
        if any(w in full_text_lower for w in ["marketed by", "manufactured by", "premise", "industrial"]):
            score -= 40.0
        if "schedule h" in full_text_lower:
            score -= 40.0
        if "gst" in full_text_lower:
            score -= 40.0

        # Factor average structural recognition confidence directly into total score weight
        avg_conf = sum(d["confidence"] for d in structured_data) / len(structured_data)
        score += avg_conf

        return score, avg_conf

    def run_inference(self, image_matrix: np.ndarray) -> list[dict]:
        """Runs immediate inference via PaddleOCR using a temporary file descriptor."""
        fd, temp_path = tempfile.mkstemp(suffix=".png")
        try:
            cv2.imwrite(temp_path, image_matrix)
            result = self.ocr.predict(temp_path)
            
            structured_data = []
            if result:
                for page in result:
                    texts = page.get("rec_texts", [])
                    scores = page.get("rec_scores", [])
                    polys = page.get("dt_polys", [])

                    for text, score, box in zip(texts, scores, polys):
                        structured_data.append({
                            "text": text,
                            "confidence": float(score),
                            "bounding_box": box
                        })
            return structured_data
        finally:
            os.close(fd)
            if os.path.exists(temp_path):
                os.remove(temp_path)

    def extract_text_and_fields(self, image_path: str) -> tuple[str, dict, float]:
        """
        Executes internal multi-pass variant searches and applies the pharmaceutical evaluation parser pipeline.
        Returns a rich dataset containing raw OCR message logs, extracted key fields, and global confidence metrics.
        """
        total_start_time = time.time()
        
        if not os.path.exists(image_path):
            raise FileNotFoundError(f"Source file not located: {image_path}")

        # Load image once and build basic matrix properties
        _, gray_baseline = ImageHelper.load_and_resize(image_path)

        # Configurable pipelines dictionary containing lazy-loaded execution sequences
        variants_pipeline = [
            ("clahe", lambda g: ImageHelper.get_variant_clahe(g)),
            ("dot_matrix", lambda g: ImageHelper.get_variant_dot_matrix(g)),
            ("adaptive_thresh", lambda g: ImageHelper.get_variant_adaptive(g)),
            ("original_gray", lambda g: ImageHelper.get_variant_original(g))
        ]

        best_variant_name = None
        best_score = -9999.0
        best_avg_confidence = 0.0
        best_structured_data = []
        winning_reason = "No valid manufacturing keywords detected across options."

        # Early Exit Multi-Pass Sequence Engine Execution
        for variant_name, fetch_variant_matrix in variants_pipeline:
            variant_start = time.time()
            variant_img = fetch_variant_matrix(gray_baseline)
            
            # Execute current variant OCR track
            current_structured = self.run_inference(variant_img)
            current_score, current_avg_conf = self.calculate_pharma_score(current_structured)
            variant_elapsed = time.time() - variant_start

            logger.info(
                f"Variant evaluated: [{variant_name}] -> Score: {current_score:.2f} | "
                f"Avg Conf: {current_avg_conf:.4f} | Regions: {len(current_structured)} | Time: {variant_elapsed:.3f}s"
            )

            # Assign and track highest scoring strategy outputs
            if current_score > best_score:
                best_score = current_score
                best_avg_confidence = current_avg_conf
                best_variant_name = variant_name
                best_structured_data = current_structured
                winning_reason = f"Highest cumulative manufacturing metrics score ({current_score:.2f})."
                ImageHelper.save_debug_image("debug_processed.png", variant_img)

            # Check Early Exit condition
            if current_score >= self.early_exit_threshold:
                winning_reason = f"Early exit triggered by hitting targeted threshold ({current_score:.2f} >= {self.early_exit_threshold})."
                logger.info(f"Bypassing remaining processing passes via early exit sequence on variant: {variant_name}")
                break

        if not best_structured_data:
            print("\n--- DEBUG: EXTRACTED OCR TEXT ---")
            print("[EMPTY OCR SELECTION RESULT]")
            print("---------------------------------\n")
            return "", {"batch": "", "mfg": "", "expiry": "", "mrp": ""}, 0.0

        # Advanced 2D Spatial Layout Sorting to keep row reading sequences un-scrambled on labels
        best_structured_data.sort(key=lambda x: np.min(np.array(x["bounding_box"])[:, 1]))
        
        rows = []
        for item in best_structured_data:
            box = np.array(item["bounding_box"])
            y_min = np.min(box[:, 1])
            y_max = np.max(box[:, 1])
            y_center = (y_min + y_max) / 2
            
            placed = False
            for row in rows:
                row_centers = [(np.min(np.array(r["bounding_box"])[:, 1]) + np.max(np.array(r["bounding_box"])[:, 1])) / 2 for r in row]
                row_heights = [np.max(np.array(r["bounding_box"])[:, 1]) - np.min(np.array(r["bounding_box"])[:, 1]) for r in row]
                avg_row_center = sum(row_centers) / len(row)
                avg_row_height = sum(row_heights) / len(row)
                
                if abs(y_center - avg_row_center) < (avg_row_height * 0.6):
                    row.append(item)
                    placed = True
                    break
            
            if not placed:
                rows.append([item])
                
        rows.sort(key=lambda r: sum([(np.min(np.array(x["bounding_box"])[:, 1]) + np.max(np.array(x["bounding_box"])[:, 1])) / 2 for x in r]) / len(r))
        
        final_lines = []
        sorted_structured_data = []
        for row in rows:
            row.sort(key=lambda x: np.min(np.array(x["bounding_box"])[:, 0]))
            final_lines.append(" ".join([item["text"] for item in row]))
            sorted_structured_data.extend(row)

        final_output_text = "\n".join(final_lines)

        # Invoke the Batch 3 extraction parser service using layout-sorted structural tokens
        parsed_fields = ExtractionService.extract_fields(sorted_structured_data)

        # Core Logging Output Specifications
        total_request_time = time.time() - total_start_time
        logger.info(f"Selected preprocessing variant: {best_variant_name}")
        logger.info(f"Manufacturing field score: {best_score:.2f}")
        logger.info(f"Average OCR confidence: {best_avg_confidence:.4f}")
        logger.info(f"Processing time: {total_request_time:.4f} seconds")
        logger.info(f"Reason why that variant won: {winning_reason}")

        # Explicit terminal extraction print sequence stream
        print("\n--- DEBUG: EXTRACTED OCR TEXT ---")
        print(final_output_text)
        print("---------------------------------\n")

        return final_output_text, parsed_fields, best_avg_confidence

ocr_service = OCRService()