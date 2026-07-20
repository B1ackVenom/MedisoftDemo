# services/ocr_service.py
import os
os.environ["PADDLE_PDX_ENABLE_MKLDNN_BYDEFAULT"] = "0"
os.environ["FLAGS_use_mkldnn"] = "0"

import cv2
import tempfile
import logging
import time
import numpy as np
import concurrent.futures
from paddleocr import PaddleOCR

from utils.image_helper import ImageHelper
from services.extraction_service import ExtractionService
from config import EARLY_EXIT_THRESHOLD, FAST_VARIANT, PARALLEL_VARIANTS

logger = logging.getLogger("ocr_service")

# ---------- STANDALONE WORKER FUNCTION (Picklable for ProcessPoolExecutor) ----------
def _perform_ocr_on_variant(variant_name: str, gray_image_path: str) -> tuple:
    """
    This function runs in a separate process. It loads its own PaddleOCR instance
    to avoid GIL blocking and safely processes one specific variant.
    """
    import cv2
    import tempfile
    import os
    from paddleocr import PaddleOCR

    # Load local instance inside the worker - GPU auto-detected
    ocr = PaddleOCR(
        use_doc_orientation_classify=False,
        use_doc_unwarping=False,
        use_textline_orientation=False,
        lang="en"
    )
    gray = cv2.imread(gray_image_path, cv2.IMREAD_GRAYSCALE)

    if variant_name == "clahe":
        variant = ImageHelper.get_variant_clahe(gray)
    elif variant_name == "dot_matrix":
        variant = ImageHelper.get_variant_dot_matrix(gray)
    elif variant_name == "adaptive_thresh":
        variant = ImageHelper.get_variant_adaptive(gray)
    else:
        variant = gray  # Fallback

    fd, temp_path = tempfile.mkstemp(suffix=".png")
    try:
        cv2.imwrite(temp_path, variant)
        # FIXED: Use .ocr() instead of .predict()
        result = ocr.ocr(temp_path)

        structured_data = []
        if result and result[0]:
            for line in result[0]:
                # paddleocr 2.x returns: [ [[x1,y1],...,[x4,y4]], (text, confidence) ]
                box = line[0]
                text, confidence = line[1]
                structured_data.append({
                    "text": text,
                    "confidence": float(confidence),
                    "bounding_box": box
                })
        return (variant_name, structured_data)
    finally:
        os.close(fd)
        if os.path.exists(temp_path):
            os.remove(temp_path)


# ---------- MAIN SERVICE CLASS ----------
class OCRService:

    def __init__(self, cache, process_pool):
        self.cache = cache
        self.pool = process_pool
        # Main-thread OCR for Fast Path (Original variant) - GPU auto-detected
        self.fast_ocr = PaddleOCR(
            use_doc_orientation_classify=False,
            use_doc_unwarping=False,
            use_textline_orientation=False,
            lang="en"
        )

    def _run_inference(self, ocr_engine, image_matrix: np.ndarray) -> list[dict]:
        """Standard inference wrapper using the provided engine."""
        fd, temp_path = tempfile.mkstemp(suffix=".png")
        try:
            cv2.imwrite(temp_path, image_matrix)
            # FIXED: Use .ocr() instead of .predict()
            result = ocr_engine.ocr(temp_path)

            structured_data = []
            if result and result[0]:
                for line in result[0]:
                    box = line[0]
                    text, confidence = line[1]
                    structured_data.append({
                        "text": text,
                        "confidence": float(confidence),
                        "bounding_box": box
                    })
            return structured_data
        finally:
            os.close(fd)
            if os.path.exists(temp_path):
                os.remove(temp_path)

    def _calculate_pharma_score(self, structured_data: list[dict]) -> tuple[float, float]:
        """Original pharma score calculation logic (preserved)."""
        if not structured_data:
            return 0.0, 0.0

        full_text_lower = " ".join([item["text"].lower() for item in structured_data])
        score = 0.0

        # Keywords
        if "batch no" in full_text_lower or "batch" in full_text_lower:
            score += 100.0
        if "b.no" in full_text_lower:
            score += 90.0
        if "lot" in full_text_lower:
            score += 90.0
        if "mfg" in full_text_lower or "mfd" in full_text_lower:
            score += 80.0
        if "expiry" in full_text_lower or "exp" in full_text_lower:
            score += 80.0
        if "mrp" in full_text_lower or "₹" in full_text_lower or "rs" in full_text_lower:
            score += 70.0

        import re
        date_patterns = re.findall(r'\b\d{2}[/\-]\d{2,4}\b', full_text_lower)
        if date_patterns:
            score += 40.0 * min(len(date_patterns), 3)

        price_patterns = re.findall(r'\b\d+\.\d{2}\b', full_text_lower)
        if price_patterns:
            score += 40.0 * min(len(price_patterns), 2)

        # Penalties
        if any(w in full_text_lower for w in ["warning", "prescription", "physician"]):
            score -= 40.0
        if any(w in full_text_lower for w in ["marketed by", "manufactured by", "premise", "industrial"]):
            score -= 40.0
        if "schedule h" in full_text_lower or "gst" in full_text_lower:
            score -= 40.0

        avg_conf = sum(d["confidence"] for d in structured_data) / len(structured_data)
        score += avg_conf
        return score, avg_conf

    def _format_output(self, structured_data: list[dict]) -> str:
        """Re-constructs the text layout exactly like your original pipeline."""
        if not structured_data:
            return ""
        structured_data.sort(key=lambda x: np.min(np.array(x["bounding_box"])[:, 1]))
        rows = []
        for item in structured_data:
            box = np.array(item["bounding_box"])
            y_min, y_max = np.min(box[:, 1]), np.max(box[:, 1])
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
        for row in rows:
            row.sort(key=lambda x: np.min(np.array(x["bounding_box"])[:, 0]))
            final_lines.append(" ".join([item["text"] for item in row]))
        return "\n".join(final_lines)

    def extract_text_and_fields_sync(self, image_path: str) -> tuple[str, dict, float]:
        """Synchronous method called from the async endpoint."""
        total_start = time.time()

        if not os.path.exists(image_path):
            raise FileNotFoundError(f"Source file not located: {image_path}")

        # 1. Load and preprocess
        _, gray_baseline = ImageHelper.load_and_resize(image_path)

        # 2. Cache Check
        cached = self.cache.get(gray_baseline)
        if cached:
            logger.info("Cache hit! Returning result instantly.")
            return cached

        # 3. FAST PATH: Run ONLY the 'original_gray' variant first
        logger.info("Running FAST PATH (original_gray)...")
        fast_variant_img = ImageHelper.get_variant_original(gray_baseline)
        fast_structured = self._run_inference(self.fast_ocr, fast_variant_img)
        fast_score, fast_avg_conf = self._calculate_pharma_score(fast_structured)
        fast_parsed = ExtractionService.extract_fields(fast_structured)

        # If fast path hits threshold AND extracted all fields -> EXIT immediately
        if fast_score >= EARLY_EXIT_THRESHOLD and all(fast_parsed.values()):
            final_text = self._format_output(fast_structured)
            result = (final_text, fast_parsed, fast_avg_conf)
            self.cache.set(gray_baseline, result)
            logger.info(f"Fast Path succeeded in {time.time() - total_start:.2f}s")
            return result

        # 4. HEAVY PATH: Run remaining 3 variants in PARALLEL processes
        logger.info("Fast Path failed. Entering PARALLEL HEAVY PATH...")

        # Write gray image to a temporary file for workers to read (avoids pickling large arrays)
        fd, gray_temp_path = tempfile.mkstemp(suffix=".png")
        try:
            cv2.imwrite(gray_temp_path, gray_baseline)
            
            # Submit tasks to ProcessPoolExecutor
            futures = []
            for variant in PARALLEL_VARIANTS:
                futures.append(self.pool.submit(_perform_ocr_on_variant, variant, gray_temp_path))

            # Wait for all parallel variants to complete
            parallel_results = []
            for future in concurrent.futures.as_completed(futures):
                variant_name, p_structured = future.result()
                p_score, p_conf = self._calculate_pharma_score(p_structured)
                parallel_results.append((variant_name, p_structured, p_score, p_conf))

        finally:
            os.close(fd)
            if os.path.exists(gray_temp_path):
                os.remove(gray_temp_path)

        # 5. Compare all results (Fast + Parallel) and pick the highest scoring one
        all_candidates = [(FAST_VARIANT, fast_structured, fast_score, fast_avg_conf)]
        all_candidates.extend(parallel_results)

        # Pick max score
        best_variant, best_structured, best_score, best_conf = max(all_candidates, key=lambda x: x[2])
        logger.info(f"Winning variant: {best_variant} (Score: {best_score:.2f})")

        # Ensure layout sorting is applied to the winner
        final_parsed = ExtractionService.extract_fields(best_structured)
        final_text = self._format_output(best_structured)

        # 6. Cache and return
        result = (final_text, final_parsed, best_conf)
        self.cache.set(gray_baseline, result)
        logger.info(f"Total processing time: {time.time() - total_start:.2f}s")
        return result


# This will be initialized in main.py and injected
ocr_service = None