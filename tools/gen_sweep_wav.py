#!/usr/bin/env python3
"""Generate the leg-sweep whoosh clips for WhackySlappy.

Writes three cartoony sweep variants (Sweep_Whoosh_01..03.wav) into
Whackyslappy/Assets/_Project/Audio/Slap/. Each clip is an airy whoosh
whose resonator centre sweeps 150 Hz up to ~500 Hz, cut off at 85% of
the clip, with a 90 -> 60 Hz boot thud landing under the cut-off.
Mono 44100 Hz, 16-bit PCM.

Stdlib only (wave, math, random, struct) - no numpy. Deterministic:
fixed seeds produce identical bytes. Run from anywhere:

    python3 tools/gen_sweep_wav.py
"""

import math
import random
import struct
import wave
from pathlib import Path

SAMPLE_RATE = 44100
OUT_DIR = (
    Path(__file__).resolve().parents[1]
    / "Whackyslappy"
    / "Assets"
    / "_Project"
    / "Audio"
    / "Slap"
)

# One entry per variant: (filename, seed, duration_s, sweep_end_Hz, r).
# Seeds and tuning differ slightly so the three whooshes are related
# but distinct; durations stay inside 0.45-0.55 s.
VARIANTS = [
    ("Sweep_Whoosh_01", 10485761, 0.48, 480.0, 0.982),
    ("Sweep_Whoosh_02", 20971523, 0.52, 500.0, 0.985),
    ("Sweep_Whoosh_03", 31457279, 0.55, 520.0, 0.988),
]


def air_layer(n, rng, sweep_end, r):
    """White noise through a two-pole resonator bandpass, enveloped."""
    block = 64  # coefficient update every 64 samples
    fade_in = int(0.008 * SAMPLE_RATE)  # 8 ms linear fade-in
    rise_end = int(0.55 * n)  # envelope rises 0 -> 1 over the first 55%
    cut_end = int(0.85 * n)  # falls to 0 at 85%; silent after
    out = []
    y1 = 0.0
    y2 = 0.0
    a0 = 1.0 - r
    b1 = 0.0
    b2 = -r * r
    for i in range(n):
        if i % block == 0:
            # Centre frequency sweeps 150 Hz -> sweep_end linearly over
            # the first 85% of the clip, then holds.
            frac = min(i / cut_end, 1.0) if cut_end > 0 else 1.0
            freq = 150.0 + (sweep_end - 150.0) * frac
            a0 = 1.0 - r
            b1 = 2.0 * r * math.cos(2.0 * math.pi * freq / SAMPLE_RATE)
            b2 = -r * r
        x = rng.uniform(-1.0, 1.0)
        y = a0 * x + b1 * y1 + b2 * y2
        y2 = y1
        y1 = y
        # Clamp the resonator output before the master envelope.
        if y > 4.0:
            y = 4.0
        elif y < -4.0:
            y = -4.0
        # Master amplitude envelope.
        if i >= cut_end:
            env = 0.0
        elif i >= rise_end:
            env = (cut_end - i) / (cut_end - rise_end)
        else:
            env = i / rise_end if rise_end > 0 else 1.0
            if fade_in > 0 and i < fade_in:
                env *= i / fade_in
        out.append(y * env)
    return out


def thud_layer(n, air_peak):
    """Boot thud: sine falling 90 Hz -> 60 Hz over the last 30%, decaying."""
    start = int(0.80 * n)  # starts at 80% so it lands under the cut-off
    span = max(n - start, 1)
    out = [0.0] * n
    amp0 = 0.9 * air_peak
    t30 = 0.7 * n
    phase = 0.0
    for i in range(start, n):
        if i >= t30:
            freq = 90.0 + (60.0 - 90.0) * ((i - t30) / (0.3 * n))
        else:
            freq = 90.0
        phase += 2.0 * math.pi * freq / SAMPLE_RATE
        u = (i - start) / span
        out[i] = amp0 * math.exp(-6.0 * u) * math.sin(phase)
    return out


def generate(seed, duration_s, sweep_end, r):
    """Mix AIR + THUD, peak-normalise to 0.9, force the last sample to 0."""
    n = int(round(duration_s * SAMPLE_RATE))
    rng = random.Random(seed)
    air = air_layer(n, rng, sweep_end, r)
    air_peak = max((abs(v) for v in air), default=0.0) or 1e-9
    thud = thud_layer(n, air_peak)
    mixed = [a + t for a, t in zip(air, thud)]
    peak = max((abs(v) for v in mixed), default=0.0) or 1.0
    scale = 0.9 / peak
    pcm = []
    for v in mixed:
        s = int(round(v * scale * 32767.0))
        if s > 32767:
            s = 32767
        elif s < -32768:
            s = -32768
        pcm.append(s)
    pcm[-1] = 0  # force the final sample to exactly 0 (no click)
    return pcm


def write_wav(path, pcm):
    """Write 16-bit signed PCM samples as a mono WAV file."""
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SAMPLE_RATE)
        w.writeframes(b"".join(struct.pack("<h", s) for s in pcm))


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    for name, seed, duration_s, sweep_end, r in VARIANTS:
        pcm = generate(seed, duration_s, sweep_end, r)
        path = OUT_DIR / (name + ".wav")
        write_wav(path, pcm)
        peak = max(abs(s) for s in pcm) / 32767.0
        rms = math.sqrt(sum((s / 32767.0) ** 2 for s in pcm) / len(pcm))
        print(f"{path.name}: seconds={len(pcm) / SAMPLE_RATE:.3f} peak={peak:.3f} rms={rms:.3f}")


if __name__ == "__main__":
    main()