# Cohesion and source-size balance

Source LOC comparison against base `0ad7c1c5351b9f5389f4a74b22cdaf5523ab9ec4`:
- Domain aggregate: 98 → 118 lines (+20).
- OrderDbContext: 679 → 684 lines (+5).
- Model snapshot: 503 → 550 lines (+47).
- Infrastructure organization guard: 190 → 244 lines (+54).
- Application organization guard: 125 → 126 lines (+1).

New production files are small and single-responsibility. No existing oversized source was expanded materially, no source-size baseline was widened, and no cosmetic split was introduced.
