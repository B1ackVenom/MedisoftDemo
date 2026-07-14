# utils/image_helper.py
import cv2
import numpy as np
import logging

logger = logging.getLogger("image_helper")

class ImageHelper:

    @staticmethod
    def load_and_resize(image_path: str) -> tuple[np.ndarray, np.ndarray]:
        """
        Loads the image and returns both the resized color image and its grayscale baseline.
        Balances precision with CPU constraints by sizing the image safely under 3000px bounds.
        """
        image = cv2.imread(image_path)
        if image is None:
            raise ValueError("Unable to read image file.")

        h, w = image.shape[:2]
        max_side = max(h, w)

        if max_side > 3000:
            scale = 3000 / max_side
            image = cv2.resize(
                image, 
                (int(w * scale), int(h * scale)), 
                interpolation=cv2.INTER_AREA
            )
        elif max_side < 1500:
            scale = 1500 / max_side
            image = cv2.resize(
                image,
                (int(w * scale), int(h * scale)),
                interpolation=cv2.INTER_CUBIC
            )

        gray = cv2.cvtColor(image, cv2.COLOR_BGR2GRAY)
        return image, gray

    @staticmethod
    def get_variant_original(gray: np.ndarray) -> np.ndarray:
        """Family A: Baseline original grayscale image."""
        return gray

    @staticmethod
    def get_variant_clahe(gray: np.ndarray) -> np.ndarray:
        """Family A: Enhanced contrast via CLAHE to eliminate packaging glare and foil highlights."""
        clahe = cv2.createCLAHE(clipLimit=3.0, tileGridSize=(8, 8))
        return clahe.apply(gray)

    @staticmethod
    def get_variant_adaptive(gray: np.ndarray) -> np.ndarray:
        """Family A: Adaptive binarization to clean up text lines with non-uniform lighting conditions."""
        clahe = cv2.createCLAHE(clipLimit=3.0, tileGridSize=(8, 8))
        enhanced = clahe.apply(gray)
        return cv2.adaptiveThreshold(
            enhanced,
            255,
            cv2.ADAPTIVE_THRESH_GAUSSIAN_C,
            cv2.THRESH_BINARY,
            31,
            5
        )

    @staticmethod
    def get_variant_dot_matrix(gray: np.ndarray) -> np.ndarray:
        """
        Family B: Optimized specifically for Dot Matrix, Stamps, and Inkjet Overprints.
        Applies a light CLAHE followed by a Median Filter to retain individual printed ink dots
        while filtering high-frequency noise from metallic foils or clear plastic sheets.
        """
        clahe = cv2.createCLAHE(clipLimit=1.5, tileGridSize=(8, 8))
        enhanced = clahe.apply(gray)
        return cv2.medianBlur(enhanced, 3)

    @staticmethod
    def save_debug_image(name: str, img: np.ndarray) -> None:
        try:
            cv2.imwrite(name, img)
            logger.info(f"Saved debug verification asset: {name}")
        except Exception as e:
            logger.warning(f"Failed to save debug asset {name}: {str(e)}")