# config.py
import os

# Current stable threshold from your existing pipeline
EARLY_EXIT_THRESHOLD = 350.0

# How many recent image hashes to keep in memory
CACHE_MAX_SIZE = 30

# The cheapest variant to run first (Fast Path)
FAST_VARIANT = "original_gray"

# The remaining variants to run in parallel if Fast Path fails
PARALLEL_VARIANTS = ["clahe", "dot_matrix", "adaptive_thresh"]

# Thread pool size for CPU-bound tasks (keeps FastAPI responsive)
MAX_CPU_WORKERS = 2