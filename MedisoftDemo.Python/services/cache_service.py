# services/cache_service.py
import cv2
import hashlib
from collections import OrderedDict
import logging

logger = logging.getLogger("cache_service")

class ImageCache:
    def __init__(self, max_size: int = 30):
        self.cache = OrderedDict()
        self.max_size = max_size

    def _get_hash(self, gray_image):
        """Compute a perceptual hash by resizing to 32x32 and hashing bytes."""
        resized = cv2.resize(gray_image, (32, 32), interpolation=cv2.INTER_AREA)
        return hashlib.md5(resized.tobytes()).hexdigest()

    def get(self, gray_image):
        key = self._get_hash(gray_image)
        if key in self.cache:
            self.cache.move_to_end(key)  # LRU update
            logger.info(f"Cache HIT for hash: {key[:8]}...")
            return self.cache[key]
        logger.info(f"Cache MISS for hash: {key[:8]}...")
        return None

    def set(self, gray_image, data):
        key = self._get_hash(gray_image)
        self.cache[key] = data
        if len(self.cache) > self.max_size:
            self.cache.popitem(last=False)