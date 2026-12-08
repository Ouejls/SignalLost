"""Generate and DSP-process Signal Lost narrative voice clips via OpenRouter Gemini TTS.

Features:
- Single source of truth: Assets/_Core/Narrative/Resources/Narrative/dialogue_table.json
- Strict SHA-256 disk cache in Tools/Audio/.tts_cache/ so repeated runs never re-bill API calls.
- Pure-NumPy broadcast DSP (48 kHz 16-bit mono PCM WAV) written to Assets/_Core/Audio/Resources/Voice/.

Examples:
  python generate_voice.py --list-models
  python generate_voice.py --group boot,l1 --dry-run
  python generate_voice.py --group boot,l1
  python generate_voice.py --group boot,l1 --reprocess-only
  python generate_voice.py --all
"""

from __future__ import annotations

import argparse
import hashlib
import io
import json
import os
import sys
import urllib.error
import urllib.request
import wave
from pathlib import Path

import numpy as np

TOOLS_DIR = Path(__file__).resolve().parent
UNITY_ROOT = TOOLS_DIR.parents[1]
DIALOGUE_TABLE = UNITY_ROOT / "Assets/_Core/Narrative/Resources/Narrative/dialogue_table.json"
VOICE_OUT_DIR = UNITY_ROOT / "Assets/_Core/Audio/Resources/Voice"
CACHE_DIR = TOOLS_DIR / ".tts_cache"
CACHE_INDEX = CACHE_DIR / "cache_index.json"

DEFAULT_MODEL = "google/gemini-3.8-flash-tts"
DEFAULT_SYSTEM_VOICE = "Erinome"
DEFAULT_GROUND_VOICE = "Aoede"
TARGET_RATE = 48000
OPENROUTER_SPEECH_URL = "https://openrouter.ai/api/v1/audio/speech"
OPENROUTER_SPEECH_MODELS_URL = "https://openrouter.ai/api/v1/audio/speech/models"
OPENROUTER_MODELS_URL = "https://openrouter.ai/api/v1/models"


def load_dialogue() -> list[dict]:
    with DIALOGUE_TABLE.open("r", encoding="utf-8") as f:
        return json.load(f)


def load_cache_index() -> dict:
    if not CACHE_INDEX.exists():
        return {}
    try:
        with CACHE_INDEX.open("r", encoding="utf-8") as f:
            return json.load(f)
    except Exception:
        return {}


def save_cache_index(index: dict) -> None:
    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    with CACHE_INDEX.open("w", encoding="utf-8") as f:
        json.dump(index, f, indent=2, ensure_ascii=False)


def cache_key(model: str, voice: str, tts_text: str, style: str, response_format: str = "wav") -> str:
    payload = {
        "model": model,
        "voice": voice,
        "tts_text": tts_text,
        "style": style,
        "response_format": response_format,
    }
    raw = json.dumps(payload, sort_keys=True, ensure_ascii=False).encode("utf-8")
    return hashlib.sha256(raw).hexdigest()[:16]


def voice_for_speaker(speaker: str, system_voice: str, ground_voice: str) -> str:
    return ground_voice if speaker.lower() == "ground" else system_voice


def api_headers(api_key: str) -> dict[str, str]:
    return {
        "Authorization": f"Bearer {api_key}",
        "Content-Type": "application/json",
        "HTTP-Referer": "https://signallost.local",
        "X-Title": "Signal Lost Exhibition TTS",
    }


def list_speech_models(api_key: str) -> None:
    req = urllib.request.Request(
        OPENROUTER_SPEECH_MODELS_URL,
        headers={"Authorization": f"Bearer {api_key}"},
        method="GET",
    )
    try:
        with urllib.request.urlopen(req, timeout=30) as resp:
            data = json.loads(resp.read().decode("utf-8"))
        print(json.dumps(data, indent=2, ensure_ascii=False))
        return
    except urllib.error.HTTPError as e:
        print(f"[INFO] {OPENROUTER_SPEECH_MODELS_URL} returned HTTP {e.code}, falling back to /api/v1/models", file=sys.stderr)

    req2 = urllib.request.Request(
        OPENROUTER_MODELS_URL,
        headers={"Authorization": f"Bearer {api_key}"},
        method="GET",
    )
    with urllib.request.urlopen(req2, timeout=30) as resp:
        data = json.loads(resp.read().decode("utf-8"))
    matches = [
        {
            "id": m.get("id"),
            "name": m.get("name"),
            "architecture": m.get("architecture"),
            "pricing": m.get("pricing"),
        }
        for m in data.get("data", [])
        if any(k in (m.get("id") or "").lower() for k in ("tts", "speech"))
        or "audio" in str(m.get("architecture", {})).lower()
    ]
    print(json.dumps(matches, indent=2, ensure_ascii=False))


def pcm_bytes_to_wav_bytes(pcm_bytes: bytes, sample_rate: int = 24000) -> bytes:
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setparams((1, 2, sample_rate, len(pcm_bytes) // 2, "NONE", "not compressed"))
        w.writeframes(pcm_bytes)
    return buf.getvalue()


def call_openrouter_tts(api_key: str, model: str, voice: str, tts_text: str, style: str) -> bytes:
    body = {
        "model": model,
        "input": tts_text,
        "voice": voice,
        "instructions": style,
        "response_format": "wav",
    }
    req = urllib.request.Request(
        OPENROUTER_SPEECH_URL,
        data=json.dumps(body).encode("utf-8"),
        headers=api_headers(api_key),
        method="POST",
    )
    try:
        with urllib.request.urlopen(req, timeout=90) as resp:
            raw = resp.read()
    except urllib.error.HTTPError as e:
        detail = e.read().decode("utf-8", errors="replace")
        raise RuntimeError(f"OpenRouter TTS HTTP {e.code}: {detail}") from e

    if len(raw) < 64:
        raise RuntimeError(f"OpenRouter TTS returned unexpectedly small payload ({len(raw)} bytes)")

    if raw[:4] == b"RIFF":
        return raw
    return pcm_bytes_to_wav_bytes(raw, sample_rate=24000)


def read_wav_float(path: Path) -> tuple[np.ndarray, int]:
    with wave.open(str(path), "rb") as w:
        channels = w.getnchannels()
        sampwidth = w.getsampwidth()
        rate = w.getframerate()
        frames = w.readframes(w.getnframes())

    if sampwidth == 2:
        data = np.frombuffer(frames, dtype="<i2").astype(np.float64) / 32768.0
    elif sampwidth == 4:
        data = np.frombuffer(frames, dtype="<i4").astype(np.float64) / 2147483648.0
    elif sampwidth == 1:
        data = (np.frombuffer(frames, dtype=np.uint8).astype(np.float64) - 128.0) / 128.0
    else:
        raise ValueError(f"Unsupported WAV sample width: {sampwidth}")

    if channels > 1:
        data = data.reshape(-1, channels).mean(axis=1)
    return data, rate


def resample_audio(x: np.ndarray, src_rate: int, dst_rate: int = TARGET_RATE) -> np.ndarray:
    if src_rate == dst_rate or len(x) == 0:
        return x
    dst_len = max(1, int(round(len(x) * dst_rate / src_rate)))
    src_t = np.linspace(0.0, 1.0, len(x), endpoint=False)
    dst_t = np.linspace(0.0, 1.0, dst_len, endpoint=False)
    return np.interp(dst_t, src_t, x)


def trim_silence(x: np.ndarray, rate: int = TARGET_RATE, threshold: float = 0.008, lead_s: float = 0.035, tail_s: float = 0.08) -> np.ndarray:
    if len(x) == 0:
        return x
    abs_x = np.abs(x)
    active = np.where(abs_x > threshold)[0]
    if len(active) == 0:
        return x
    start = max(0, int(active[0]) - int(lead_s * rate))
    end = min(len(x), int(active[-1]) + int(tail_s * rate))
    return x[start:end]


def fft_band_filter(x: np.ndarray, rate: int, low_hz: float | None, high_hz: float | None, order: int = 4) -> np.ndarray:
    n = len(x)
    if n == 0:
        return x
    freqs = np.fft.rfftfreq(n, 1.0 / rate)
    resp = np.ones_like(freqs)
    if low_hz is not None and low_hz > 0:
        resp *= (1.0 + (low_hz / np.maximum(freqs, 0.1)) ** (2 * order)) ** -0.5
        resp[0] = 0.0
    if high_hz is not None and high_hz > 0:
        resp *= (1.0 + (freqs / high_hz) ** (2 * order)) ** -0.5
    return np.fft.irfft(np.fft.rfft(x) * resp, n)


def fft_presence_shelf(x: np.ndarray, rate: int, center_hz: float = 3400.0, gain_db: float = 2.0) -> np.ndarray:
    n = len(x)
    if n == 0:
        return x
    freqs = np.fft.rfftfreq(n, 1.0 / rate)
    boost = 10.0 ** (gain_db / 20.0) - 1.0
    shape = 1.0 + boost * np.exp(-0.5 * ((np.log2(np.maximum(freqs, 20.0) / center_hz)) / 0.7) ** 2)
    shape[0] = 1.0
    return np.fft.irfft(np.fft.rfft(x) * shape, n)


def soft_compress(x: np.ndarray, drive: float = 1.25) -> np.ndarray:
    rms = max(float(np.sqrt(np.mean(x * x))), 1e-4)
    normed = x * (0.18 / rms)
    return np.tanh(normed * drive) / np.tanh(drive)


def apply_space_reverb(
    x: np.ndarray,
    rate: int,
    rt60: float,
    pre_delay_s: float,
    early_taps: list[tuple[float, float]],
    wet: float,
    low_hz: float,
    high_hz: float,
    tail_pad_s: float,
) -> np.ndarray:
    """Energy-normalized space reverb so wet is an exact RMS wet-to-dry ratio."""
    tail_pad = int(round(tail_pad_s * rate))
    ir_len = max(int(round((rt60 + pre_delay_s + 0.12) * rate)), int(0.12 * rate))
    ir = np.zeros(ir_len, dtype=np.float64)

    for delay_s, gain in early_taps:
        idx = int(round(delay_s * rate))
        if idx < ir_len:
            ir[idx] += gain

    rng = np.random.default_rng(136071)
    pre_delay = int(round(pre_delay_s * rate))
    if pre_delay < ir_len - 16:
        t = np.arange(ir_len - pre_delay, dtype=np.float64) / rate
        decay = np.exp(-6.907755 * t / max(rt60, 0.02))
        rise = np.clip(t / max(0.008, pre_delay_s * 0.5), 0.0, 1.0)
        end_fade = np.clip((t[-1] - t) / min(0.06, t[-1] * 0.35), 0.0, 1.0)
        diffuse = rng.normal(size=len(t))
        diffuse = fft_band_filter(diffuse, rate, low_hz, high_hz, order=2)
        diffuse /= max(float(np.sqrt(np.mean(diffuse * diffuse))), 1e-4)
        ir[pre_delay:] += diffuse * decay * rise * end_fade * 0.22

    # Critical: normalize total IR L2 energy to 1.0 so `wet` strictly controls wet/dry balance.
    ir_energy = max(float(np.sqrt(np.sum(ir * ir))), 1e-6)
    ir = ir / ir_energy

    n_conv = len(x) + tail_pad
    n_fft = 1 << int(np.ceil(np.log2(n_conv + ir_len)))
    wet_sig = np.fft.irfft(np.fft.rfft(x, n=n_fft) * np.fft.rfft(ir, n=n_fft), n=n_fft)[:n_conv]

    dry_padded = np.zeros(n_conv, dtype=np.float64)
    dry_padded[: len(x)] = x
    return dry_padded + wet * wet_sig


def mic_click(rng: np.random.Generator, rate: int, duration_s: float = 0.012, amp: float = 0.018) -> np.ndarray:
    n = int(round(duration_s * rate))
    t = np.linspace(0.0, 1.0, n)
    env = np.sin(np.pi * t) ** 2
    noise = fft_band_filter(rng.normal(size=n), rate, 900.0, 4800.0, order=2)
    noise /= max(float(np.sqrt(np.mean(noise * noise))), 1e-4)
    return noise * env * amp


def radio_static_bed(rng: np.random.Generator, length: int, rate: int, level_db: float, crackle: bool = False) -> np.ndarray:
    raw = rng.normal(size=length)
    bed = fft_band_filter(raw, rate, 300.0, 5400.0, order=2)
    bed /= max(float(np.sqrt(np.mean(bed * bed))), 1e-4)
    if crackle:
        spikes = (rng.random(length) < 0.0014).astype(np.float64) * rng.normal(size=length) * 2.5
        bed = bed + fft_band_filter(spikes, rate, 800.0, 5200.0, order=2)
    return bed * (10.0 ** (level_db / 20.0))


def ground_alarm_bed(length: int, rate: int) -> np.ndarray:
    t = np.arange(length, dtype=np.float64) / rate
    cycle = np.mod(t, 1.15)
    gate = ((cycle < 0.22) | ((cycle >= 0.32) & (cycle < 0.54))).astype(np.float64)
    smooth_gate = fft_band_filter(gate, rate, None, 25.0, order=2)
    smooth_gate = np.clip(smooth_gate, 0.0, 1.0)
    klaxon = 0.65 * np.sin(2.0 * np.pi * 510.0 * t) + 0.35 * np.sin(2.0 * np.pi * 382.0 * t)
    klaxon = fft_band_filter(klaxon * smooth_gate, rate, 180.0, 1050.0, order=3)
    return klaxon * 0.055


def inject_mid_static_burst(x: np.ndarray, rng: np.random.Generator, rate: int) -> np.ndarray:
    # Locate the natural mid-line pause ("Hold it steady... [pause] ...that's enough")
    n = len(x)
    win = int(0.14 * rate)
    lo = int(n * 0.20)
    hi = max(lo + win + 1, int(n * 0.72))
    best_i = n // 2
    best_e = float("inf")
    step = max(1, int(0.01 * rate))
    for i in range(lo, hi - win, step):
        e = float(np.mean(x[i : i + win] ** 2))
        if e < best_e:
            best_e = e
            best_i = i

    burst_len = int(0.22 * rate)
    start = max(0, min(n - burst_len, best_i - int(0.03 * rate)))
    end = start + burst_len
    t = np.linspace(0.0, 1.0, burst_len)
    env = np.sin(np.pi * t) ** 0.7
    burst = fft_band_filter(rng.normal(size=burst_len), rate, 420.0, 5200.0, order=2)
    burst /= max(float(np.sqrt(np.mean(burst * burst))), 1e-4)
    out = x.copy()
    out[start:end] = out[start:end] * (1.0 - 0.85 * env) + burst * 0.24 * env
    return out


def apply_mix_profile(audio: np.ndarray, src_rate: int, profile: str, line_id: str) -> np.ndarray:
    rng = np.random.default_rng(int(hashlib.sha256(line_id.encode("utf-8")).hexdigest()[:8], 16))
    x = resample_audio(audio, src_rate, TARGET_RATE)
    x = trim_silence(x, TARGET_RATE)
    if len(x) == 0:
        return x

    if profile.startswith("system_"):
        x = fft_band_filter(x, TARGET_RATE, 120.0, None, order=3)
        x = fft_presence_shelf(x, TARGET_RATE, center_hz=3800.0, gain_db=2.6)
        x = soft_compress(x, drive=1.12)

        if profile == "system_shaft":
            # 39x142m vertical utility shaft: larger space, still crisp and intelligible
            x = apply_space_reverb(
                x, TARGET_RATE,
                rt60=0.55, pre_delay_s=0.020,
                early_taps=[(0.020, 0.50), (0.045, 0.35), (0.078, 0.22)],
                wet=0.20, low_hz=450.0, high_hz=5200.0, tail_pad_s=0.50,
            )
        elif profile == "system_airlock":
            # Compact steel airlock chamber
            x = apply_space_reverb(
                x, TARGET_RATE,
                rt60=0.20, pre_delay_s=0.008,
                early_taps=[(0.009, 0.60), (0.019, 0.38), (0.033, 0.22)],
                wet=0.14, low_hz=600.0, high_hz=6200.0, tail_pad_s=0.22,
            )
        elif profile == "system_eva_helmet":
            # Vacuum EVA: internal helmet / robot chassis acoustic enclosure (ultra-short, intimate)
            x = fft_presence_shelf(x, TARGET_RATE, center_hz=1250.0, gain_db=1.4)
            x = apply_space_reverb(
                x, TARGET_RATE,
                rt60=0.055, pre_delay_s=0.002,
                early_taps=[(0.003, 0.65), (0.007, 0.40), (0.013, 0.22)],
                wet=0.10, low_hz=350.0, high_hz=5400.0, tail_pad_s=0.08,
            )
        else:
            # system_cabin / system_pa: clean pressurized module / corridor / control cabin
            x = apply_space_reverb(
                x, TARGET_RATE,
                rt60=0.28, pre_delay_s=0.012,
                early_taps=[(0.012, 0.55), (0.026, 0.35), (0.044, 0.20)],
                wet=0.13, low_hz=500.0, high_hz=6500.0, tail_pad_s=0.28,
            )
    else:
        # Near-future wideband digital headset comms (natural, clean, non-retro)
        x = fft_band_filter(x, TARGET_RATE, 180.0, 6800.0, order=2)
        x = fft_presence_shelf(x, TARGET_RATE, center_hz=2800.0, gain_db=1.5)
        x = soft_compress(x, drive=1.18)

        if profile == "ground_final":
            x = inject_mid_static_burst(x, rng, TARGET_RATE)

        if profile != "ground_clean":
            amp = 0.018 if profile == "ground_l2" else 0.022
            head = mic_click(rng, TARGET_RATE, duration_s=0.012, amp=amp)
            tail = mic_click(rng, TARGET_RATE, duration_s=0.014, amp=amp)
            pad = int(0.018 * TARGET_RATE)
            x = np.concatenate([head, np.zeros(pad), x, np.zeros(pad), tail])

        if profile == "ground_l2":
            x = x + radio_static_bed(rng, len(x), TARGET_RATE, level_db=-44.0, crackle=False)
        elif profile == "ground_l3":
            x = x + radio_static_bed(rng, len(x), TARGET_RATE, level_db=-35.0, crackle=True)
        elif profile == "ground_alarm":
            x = x + radio_static_bed(rng, len(x), TARGET_RATE, level_db=-32.0, crackle=True)
            x = x + ground_alarm_bed(len(x), TARGET_RATE)
        elif profile == "ground_final":
            x = x + radio_static_bed(rng, len(x), TARGET_RATE, level_db=-25.0, crackle=True)

        x = fft_band_filter(x, TARGET_RATE, 160.0, 7200.0, order=2)

    # Smooth edges & peak normalize to -1.5 dBFS
    fade_in = min(len(x) // 4, int(0.008 * TARGET_RATE))
    fade_out = min(len(x) // 4, int((0.035 if profile.startswith("system_") else 0.010) * TARGET_RATE))
    if fade_in > 1:
        x[:fade_in] *= np.linspace(0.0, 1.0, fade_in)
    if fade_out > 1:
        x[-fade_out:] *= np.linspace(1.0, 0.0, fade_out)

    peak = max(float(np.max(np.abs(x))), 1e-6)
    target_peak = 10.0 ** (-1.5 / 20.0)
    x = x * (target_peak / peak)
    return x


def write_wav_16bit(path: Path, x: np.ndarray, rate: int = TARGET_RATE) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    samples = np.rint(np.clip(x, -1.0, 1.0) * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as w:
        w.setparams((1, 2, rate, len(samples), "NONE", "not compressed"))
        w.writeframes(samples.tobytes())


def filter_entries(entries: list[dict], groups: set[str] | None, ids: set[str] | None, run_all: bool) -> list[dict]:
    if run_all:
        return entries
    selected = []
    for entry in entries:
        if groups and entry["group"] in groups:
            selected.append(entry)
        elif ids and entry["id"] in ids:
            selected.append(entry)
    return selected


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate Signal Lost voice lines via OpenRouter Gemini TTS with strict disk cache.")
    parser.add_argument("--list-models", action="store_true", help="Query OpenRouter speech/TTS models and exit.")
    parser.add_argument("--group", type=str, default="", help="Comma-separated groups (e.g. boot,l1).")
    parser.add_argument("--ids", type=str, default="", help="Comma-separated line IDs.")
    parser.add_argument("--all", action="store_true", help="Process all 24 dialogue entries.")
    parser.add_argument("--dry-run", action="store_true", help="Print cache status and planned actions without calling API or writing files.")
    parser.add_argument("--reprocess-only", action="store_true", help="Re-run DSP from existing cached raw WAV files only (never calls API).")
    parser.add_argument("--model", type=str, default=DEFAULT_MODEL, help=f"OpenRouter TTS model slug (default: {DEFAULT_MODEL}).")
    parser.add_argument("--system-voice", type=str, default=DEFAULT_SYSTEM_VOICE, help=f"Gemini voice for System (default: {DEFAULT_SYSTEM_VOICE}).")
    parser.add_argument("--ground-voice", type=str, default=DEFAULT_GROUND_VOICE, help=f"Gemini voice for Ground (default: {DEFAULT_GROUND_VOICE}).")
    args = parser.parse_args()

    api_key = os.environ.get("OPENROUTER_API_KEY", "").strip()
    if args.list_models:
        if not api_key:
            print("ERROR: OPENROUTER_API_KEY is not set.", file=sys.stderr)
            return 2
        list_speech_models(api_key)
        return 0

    groups = {g.strip() for g in args.group.split(",") if g.strip()}
    ids = {i.strip() for i in args.ids.split(",") if i.strip()}
    if not (args.all or groups or ids):
        parser.error("Specify --group, --ids, --all, or --list-models.")

    entries = load_dialogue()
    selected = filter_entries(entries, groups or None, ids or None, args.all)
    if not selected:
        print("No dialogue entries matched the filter.", file=sys.stderr)
        return 1

    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    VOICE_OUT_DIR.mkdir(parents=True, exist_ok=True)
    index = load_cache_index()

    hits = 0
    misses = 0
    for entry in selected:
        line_id = entry["id"]
        voice = voice_for_speaker(entry["speaker"], args.system_voice, args.ground_voice)
        tts_text = entry["tts_text"]
        style = entry["style"]
        profile = entry["mix_profile"]
        h = cache_key(args.model, voice, tts_text, style, "wav")
        cached_wav = CACHE_DIR / f"{line_id}_{h}.wav"
        out_wav = VOICE_OUT_DIR / f"{line_id}.wav"

        is_hit = cached_wav.exists() and cached_wav.stat().st_size > 44
        if is_hit:
            hits += 1
            status = "[CACHE HIT]"
        else:
            misses += 1
            status = "[CACHE MISS]" if args.reprocess_only or args.dry_run else "[API CALL]"

        print(f"{status} {line_id} | speaker={entry['speaker']} voice={voice} profile={profile} hash={h}")
        if args.dry_run:
            continue

        if not is_hit:
            if args.reprocess_only:
                print(f"  -> Skipping {line_id} (--reprocess-only and cache missing)")
                continue
            if not api_key:
                print("ERROR: OPENROUTER_API_KEY is not set for API call.", file=sys.stderr)
                return 2
            wav_bytes = call_openrouter_tts(api_key, args.model, voice, tts_text, style)
            cached_wav.write_bytes(wav_bytes)
            index[line_id] = {
                "hash": h,
                "model": args.model,
                "voice": voice,
                "file": cached_wav.name,
                "tts_text": tts_text,
            }
            save_cache_index(index)

        raw_audio, src_rate = read_wav_float(cached_wav)
        processed = apply_mix_profile(raw_audio, src_rate, profile, line_id)
        write_wav_16bit(out_wav, processed, TARGET_RATE)
        dur = len(processed) / TARGET_RATE
        print(f"  -> Wrote {out_wav.relative_to(UNITY_ROOT)} ({dur:.2f}s @ {TARGET_RATE} Hz)")

    print(f"Summary: {len(selected)} selected | cache hits={hits}, misses/calls={misses}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
