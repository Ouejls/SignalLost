"""Render the station's original foley library. Run with Python and NumPy from any directory."""

from pathlib import Path
import wave
import zlib

import numpy as np

RATE = 48000
BANK = Path(__file__).resolve().parents[2] / "Assets/_Core/Audio/Resources/StationAudio"


def clock(seconds):
    return np.arange(round(RATE * seconds), dtype=float) / RATE


def osc(freq, t):
    if np.ndim(freq) == 0:
        return np.sin(2 * np.pi * freq * t)
    return np.sin(2 * np.pi / RATE * np.cumsum(freq))


def ramp(x):
    s = np.clip(x, 0, 1)
    return s * s * (3 - 2 * s)


def edges(t, attack, release):
    return ramp(t / attack) * ramp((t[-1] - t) / release)


class Take:
    def __init__(self, name, index):
        self.rng = np.random.default_rng(zlib.crc32(f"{name}/{index}".encode()))

    def band(self, t, low, high):
        f = np.fft.rfftfreq(len(t), 1 / RATE)
        response = (1 + (low / np.maximum(f, 0.1)) ** 6) ** -0.5 * (1 + (f / high) ** 8) ** -0.5
        response[0] = 0
        x = np.fft.irfft(np.fft.rfft(self.rng.normal(size=len(t))) * response, len(t))
        return x / max(np.sqrt(np.mean(x * x)), 0.0001)

    def strike(self, modes, seconds, grit=1800, noise=0.45, attack=0.0012):
        t = clock(seconds)
        detune = self.rng.uniform(0.965, 1.035)
        out = np.zeros(len(t))
        for i, freq in enumerate(modes):
            drift = 1 + 0.013 * np.exp(-t / 0.012)
            freq = freq * detune * self.rng.uniform(0.995, 1.005)
            weight = self.rng.uniform(0.86, 1.12) / (1 + 0.56 * i)
            out += weight * osc(freq * drift, t) * np.exp(-t / (seconds * 0.22 / (1 + 0.23 * i)))
        out += noise * self.band(t, grit * 0.38, min(12000, grit * 2.5)) * np.exp(-t / 0.012)
        return out * edges(t, attack, min(0.04, seconds * 0.16))

    def rub(self, seconds, low, high, teeth, attack=0.025):
        t = clock(seconds)
        pressure = 0.20 + 0.80 * (0.5 + 0.5 * osc(teeth * (0.70 + 0.59 * t / seconds), t)) ** 3
        x = (
            0.57 * self.band(t, low, high)
            + 0.26 * self.band(t, low * 0.42, low * 1.5)
            + 0.18 * osc(low * 1.51, t)
        )
        return x * pressure * edges(t, attack, min(0.11, seconds * 0.3))

    def burst(self, seconds, low, high, decay):
        t = clock(seconds)
        return self.band(t, low, high) * np.exp(-t / decay) * edges(t, 0.003, min(0.075, seconds * 0.3))


def arrange(parts):
    n = max(round(offset * RATE) + len(x) for offset, g, x in parts)
    out = np.zeros(n)
    for offset, gain, sig in parts:
        i = round(offset * RATE)
        out[i : i + len(sig)] += gain * sig
    return out


def body_reflections(x, room):
    if room == 0:
        return x
    return arrange(
        [
            (0, 1, x),
            (0.019, 0.18 * room, x),
            (0.043, 0.115 * room, x),
            (0.077, 0.065 * room, x),
            (0.126, 0.037 * room, x),
        ]
    )


def pulse(freq, seconds, decay):
    t = clock(seconds)
    return (
        (osc(freq, t) + 0.28 * osc(freq * 2, t) + 0.07 * osc(freq * 3.08, t))
        * np.exp(-t / decay)
        * edges(t, 0.004, 0.018)
    )


# Modes in Hz, decay length, exciter band, noise proportion, early-reflection level, number of performances.
HITS = {
    "Grip": ((370, 819, 1440, 2140), 0.125, 2010, 0.54, 0.22, 3),
    "Release": ((265, 731, 1406), 0.105, 1120, 0.37, 0.20, 2),
    "Tooth": ((490, 1280, 2180, 3490), 0.082, 3150, 0.65, 0.32, 5),
    "BoltFree": ((230, 650, 1120, 1720), 0.23, 2330, 0.59, 0.46, 3),
    "DropBolt": ((758, 1590, 2630, 3920), 0.40, 3130, 0.20, 0.61, 4),
    "DropModule": ((126, 326, 595, 973), 0.23, 1220, 0.87, 0.40, 3),
    "Wall": ((97, 219, 455, 779, 1450), 0.43, 1590, 0.79, 0.70, 3),
    "Pipe": ((111, 287, 584, 917, 1470, 2097), 1.05, 2250, 0.78, 1.0, 4),
    "Knockback": ((229, 507, 936, 1760), 0.25, 2190, 0.90, 0.48, 2),
    "EvaClick": ((246, 639, 1020), 0.11, 790, 0.45, 0.025, 3),
    "Endstop": ((84, 192, 390, 862), 0.63, 1560, 0.92, 0.49, 3),
    "PinFree": ((420, 1110, 2529, 3660), 0.29, 2760, 0.48, 0.23, 2),
    "WheelTick": ((318, 813, 1559, 2590), 0.113, 1760, 0.39, 0.40, 5),
    "Recoil": ((116, 304, 710, 1299), 0.50, 1290, 0.83, 0.57, 2),
    "RodTray": ((383, 916, 1860, 2811), 0.64, 1920, 0.64, 0.60, 2),
    "TitleLatch": ((192, 562, 1129), 0.082, 2010, 0.62, 0, 1),
    "EmptyJaw": ((274, 718, 1560), 0.074, 1260, 0.57, 0.02, 3),
    "BusRelay": ((460, 1080, 2180), 0.114, 2080, 0.65, 0.18, 4),
}


def gesture(name, v):
    s = v.strike
    r = v.rub
    b = v.burst
    if name in HITS:
        modes, d, grit, noise, room, _ = HITS[name]
        return body_reflections(s(modes, d, grit, noise), room)
    if name == "GrateStep":
        return body_reflections(
            arrange(
                [
                    (0, 0.75, s((104, 263, 647, 1213), 0.17, 1340, 0.61)),
                    (0.036, 0.38, r(0.105, 270, 1610, 21)),
                    (0.083, 0.43, s((361, 927, 1860), 0.20, 1930, 0.42)),
                ]
            ),
            0.26,
        )
    if name == "Beacon":
        return arrange([(0, 0.21, b(0.13, 460, 1390, 0.043)), (0.085, 0.62, pulse(942, 0.16, 0.054))])
    if name == "StartRelay":
        return arrange(
            [
                (0, 0.62, s((280, 720, 1710), 0.13)),
                (0.068, 0.83, s((128, 291, 676), 0.29)),
                (0.16, 0.31, pulse(632.5, 0.24, 0.08)),
            ]
        )
    if name == "LinkBreak":
        return arrange(
            [
                (0, 0.70, pulse(632.5, 0.11, 0.034)),
                (0.095, 0.62, b(0.12, 780, 2600, 0.036)),
                (0.24, 0.42, pulse(302, 0.15, 0.04)),
            ]
        )
    if name == "GravityCatch":
        return arrange([(0, 0.65, r(0.27, 152, 730, 12)), (0.18, 0.86, s((157, 318, 906), 0.30))])
    if name == "Reroute":
        return arrange(
            [
                (0, 0.75, s((377, 941, 1661), 0.18)),
                (0.09, 0.45, r(0.19, 215, 1360, 21)),
                (0.28, 0.87, s((205, 520, 1040), 0.25)),
            ]
        )
    if name == "WindowIn":
        t = clock(0.36)
        return (osc(430 + 39 * (1 - t / 0.36) ** 2, t) + 0.63 * osc(430, t)) * edges(t, 0.055, 0.12)
    if name == "TrimEdge":
        return arrange(
            [
                (0, 0.59, r(0.15, 234, 1270, 22)),
                (0.07, 0.81, s((217, 574, 1340), 0.24)),
                (0.19, 0.39, pulse(370, 0.12, 0.039)),
            ]
        )
    if name == "TrimHome":
        return arrange([(0, 0.54, s((230, 529, 1037), 0.18)), (0.074, 0.48, pulse(553, 0.18, 0.054))])
    if name == "DebrisPass":
        t = clock(0.54)
        sweep = v.band(t, 180, 1470) * np.exp(-(((t - 0.25) / 0.108) ** 2))
        return (sweep + 0.24 * osc(420 - 290 * t / 0.54, t)) * edges(t, 0.085, 0.24)
    if name == "Transfer":
        return arrange(
            [
                (0, 0.70, s((182, 431, 963), 0.18)),
                (0.092, 0.47, pulse(474, 0.13, 0.045)),
                (0.225, 0.56, pulse(632.5, 0.32, 0.105)),
            ]
        )
    if name == "Join":
        return arrange([(0, 0.72, pulse(942, 0.073, 0.027)), (0.14, 1, pulse(632.5, 0.40, 0.089))])
    if name == "Reply":
        return pulse(632.5, 0.43, 0.107)
    if name == "Lost":
        return arrange([(0, 0.80, b(0.105, 670, 2890, 0.055)), (0.19, 0.51, b(0.19, 380, 1550, 0.068))])
    if name == "Cut":
        return arrange(
            [(0, 0.62, b(0.19, 740, 2640, 0.060)), (0.14, 0.46, s((240, 560, 1118), 0.19, 1560, 0.48))]
        )
    if name == "Calibrate":
        t = clock(0.49)
        return (osc(518 + 45 * (1 - t / 0.49) ** 2, t) + osc(518, t)) * 0.32 * edges(t, 0.11, 0.18)
    if name.startswith("Read"):
        if name == "ReadEmpty":
            return b(0.055, 700, 1700, 0.015)
        parts = [(0, 0.35, b(0.034, 800, 1970, 0.010)), (0.075, 0.60, pulse(700, 0.081, 0.024))]
        if name == "ReadBoth":
            parts.append((0.20, 0.65, pulse(870, 0.092, 0.029)))
        return arrange(parts)
    if name == "Hinge":
        return arrange(
            [
                (0, 0.60, s((140, 360, 813), 0.22)),
                (0.095, 1, r(0.75, 132, 1340, 18)),
                (0.88, 0.75, s((112, 337, 770), 0.29)),
            ]
        )
    if name == "Extract":
        return arrange(
            [(0, 0.68, r(0.28, 260, 1550, 29)), (0.245, 0.88, s((286, 760, 1418), 0.17, 1650))]
        )
    if name == "Arc":
        return arrange(
            [
                (0, 1, b(0.065, 1030, 6380, 0.013)),
                (0.044, 0.55, b(0.09, 760, 4220, 0.028)),
                (0.092, 0.39, s((140, 510, 1320), 0.24)),
            ]
        )
    if name == "Reject":
        return arrange(
            [(0, 0.90, r(0.23, 426, 2650, 25)), (0.205, 0.70, s((310, 760, 1470), 0.15, 1840))]
        )
    if name == "Seat":
        return body_reflections(
            arrange(
                [
                    (0, 0.68, s((450, 1010, 2030), 0.105, 2200, 0.62)),
                    (0.073, 1, s((156, 370, 880), 0.39, 1290, 0.50)),
                ]
            ),
            0.28,
        )
    if name == "Power":
        t = clock(1.75)
        return arrange(
            [
                (0, 0.35, s((276, 710), 0.14)),
                (0.17, 0.28, s((341, 812), 0.14)),
                (0.34, 0.31, s((407, 991), 0.2)),
                (
                    0.12,
                    0.62,
                    (osc(63 + 37 * ramp(t / 1.3), t) + 0.32 * osc(185, t) + 0.15 * v.band(t, 94, 750))
                    * edges(t, 0.39, 0.63),
                ),
            ]
        )
    if name == "Tension":
        return r(0.45, 114, 1320, 28)
    if name == "Spring":
        t = clock(0.58)
        return (
            (0.72 * osc(340 - 167 * ramp(t / 0.48) + 13 * osc(15, t), t) + 0.32 * v.band(t, 160, 980))
            * np.exp(-t / 0.14)
            * edges(t, 0.004, 0.08)
        )
    if name == "EvaLock":
        return arrange(
            [(0, 0.66, s((315, 660, 1080), 0.116, 1080)), (0.051, 1, s((146, 409, 725), 0.25, 930))]
        )
    if name == "Link":
        return arrange(
            [
                (0, 0.23, r(0.37, 120, 860, 12)),
                (0.38, 0.55, pulse(942, 0.073, 0.024)),
                (0.52, 0.96, pulse(632.5, 0.65, 0.15)),
            ]
        )
    if name == "Jettison":
        return body_reflections(
            arrange(
                [
                    (0, 1, s((65, 143, 311, 792, 1157), 1.16, 1480, 0.77)),
                    (0.12, 0.56, s((113, 283, 599, 917), 0.67, 1670)),
                    (0.26, 0.38, b(0.69, 56, 580, 0.16)),
                ]
            ),
            0.72,
        )
    if name == "Overload":
        return arrange([(0, 0.81, s((92, 250, 596), 0.28, 1300)), (0.035, 1, b(0.67, 250, 2800, 0.18))])
    if name == "LargeLatch":
        return body_reflections(
            arrange(
                [(0, 0.56, r(0.12, 210, 1390, 24)), (0.096, 1, s((140, 333, 704, 1470), 0.39, 1780))]
            ),
            0.37,
        )
    if name == "Alert":
        return arrange([(0, 1, pulse(512, 0.12, 0.055)), (0.142, 0.69, pulse(368, 0.13, 0.047))])
    if name == "PhaseLock":
        return arrange(
            [
                (0, 0.72, pulse(196, 0.66, 0.19)),
                (0.08, 0.50, pulse(295, 0.58, 0.165)),
                (0.14, 0.48, pulse(393, 0.53, 0.145)),
            ]
        )
    if name == "Ignite":
        t = clock(3.85)
        freq = 55 + 14 * np.exp(-t / 0.48)
        engine = (
            0.72 * osc(freq, t)
            + 0.37 * osc(2 * freq, t)
            + 0.27 * osc(4 * freq, t)
            + 0.125 * osc(6.04 * freq, t)
        )
        air = (0.48 * v.band(t, 48, 430) + 0.21 * v.band(t, 430, 1750)) * (0.89 + 0.11 * osc(7.2, t))
        return body_reflections(
            arrange(
                [
                    (0, 1.15, s((87, 174, 376, 728, 1180), 0.78, 2430, 0.9)),
                    (0.096, 0.79, s((59, 130, 278, 552), 1.23, 1340)),
                    (0.052, 1.15, (engine + air) * edges(t, 0.29, 2.31)),
                ]
            ),
            0.43,
        )
    if name == "Dock":
        return arrange(
            [
                (0, 1, s((77, 187, 423, 970), 0.79)),
                (0.24, 0.65, s((260, 641, 1360), 0.27)),
                (0.53, 0.58, s((359, 822, 1650), 0.27)),
                (0.83, 0.51, r(0.19, 323, 2100, 32)),
            ]
        )
    if name == "Chute":
        return arrange(
            [
                (0, 0.62, s((265, 794, 1350), 0.32)),
                (0.19, 0.47, s((145, 352, 760), 0.42)),
                (0.43, 0.25, s((83, 214, 502), 0.57)),
            ]
        )
    if name == "HissOff":
        return arrange([(0, 0.74, b(0.60, 620, 2710, 0.15)), (0.36, 0.49, s((223, 550, 874), 0.20))])
    raise KeyError(name)


# Periodic modulation, harmonic carriers and Fourier-filtered noise meet across the loop boundary.
# Frequency ratios are quantised to the loop length to avoid a phase jump on the wrap.
LOOPS = {
    "Cabin": (6, 82, 68, 760, 0.57, 0.29, 1),
    "ShaftAir": (6, 65, 65, 590, 0.76, 0.19, 2),
    "Hull": (5, 76, 55, 380, 0.22, 0.24, 1),
    "CableAir": (3, 121, 145, 1480, 0.78, 0.11, 3),
    "Thruster": (3, 98, 125, 910, 0.72, 0.29, 4),
    "Strain": (4, 74, 115, 1400, 0.50, 0.34, 9),
    "Rail": (3, 141, 130, 1400, 0.68, 0.20, 21),
    "Flywheel": (4, 83, 118, 1830, 0.32, 0.42, 3),
    "Turbine": (4, 66, 75, 1490, 0.58, 0.38, 5),
    "Hydraulic": (3, 109, 170, 1370, 0.50, 0.33, 14),
    "Resonance": (4, 98, 82, 690, 0.19, 0.48, 2),
    "Leak": (4, 212, 590, 3250, 0.93, 0.07, 3),
    "Reactor": (5, 73, 92, 790, 0.39, 0.37, 3),
    "Cooler": (5, 155, 190, 1320, 0.70, 0.17, 2),
    "ExteriorPass": (5, 64, 62, 790, 0.48, 0.51, 8),
}


def loop(name, v):
    d, base, lo, hi, grain, motor, teeth = LOOPS[name]
    t = clock(d)

    def periodic(freq):
        return 2 * np.pi * round(freq * d) * t / d

    flutter = np.sin(periodic(1 / d)) * 0.20 + 0.09 * np.sin(periodic(3 / d))
    carriers = (
        np.sin(periodic(base) + flutter)
        + 0.46 * np.sin(periodic(2.0 * base) + 0.28 * flutter)
        + 0.27 * np.sin(periodic(4.02 * base) + 0.4 * flutter)
    )
    texture = 0.70 * v.band(t, lo, hi) + 0.26 * v.band(t, hi * 0.60, hi * 1.45)
    p = (0.5 + 0.5 * np.sin(periodic(teeth) + flutter)) ** 3
    if name in ("Strain", "Rail", "Hydraulic"):
        texture *= 0.37 + 0.86 * p
    if name == "Flywheel":
        carriers += 0.28 * np.sin(periodic(base * 6.3) + flutter) * (0.3 + 0.7 * p)
    if name == "ExteriorPass":
        # Blade harmonics remain audible on small exhibition speakers.
        carriers += 0.32 * np.sin(periodic(base * 5) + flutter) * (0.35 + 0.65 * p)
        texture *= 0.66 + 0.34 * p
    if name == "CableAir":
        texture *= 0.88 + 0.12 * np.sin(periodic(2 / d))
    x = motor * carriers + grain * texture
    return x * (0.91 + 0.065 * np.sin(periodic(1 / d)) + 0.025 * np.cos(periodic(3 / d)))


def write(name, index, x, is_loop):
    x = np.asarray(x, dtype=float)
    if not is_loop:
        x *= edges(clock(len(x) / RATE), 0.0012, 0.006)
    x -= x.mean() if is_loop else 0
    x = np.tanh(x * 0.82)
    if is_loop:
        gain = min(0.24 / max(np.sqrt(np.mean(x * x)), 0.001), 0.80 / max(np.abs(x).max(), 0.001))
    else:
        gain = 0.82 / max(np.abs(x).max(), 0.001)
    samples = np.rint(np.clip(x * gain, -1, 1) * 32767).astype("<i2")
    with wave.open(str(BANK / f"{name}_{index+1:02}.wav"), "wb") as w:
        w.setparams((1, 2, RATE, len(x), "NONE", "not compressed"))
        w.writeframes(samples.tobytes())


if __name__ == "__main__":
    BANK.mkdir(parents=True, exist_ok=True)
    extra = {
        "GrateStep": 4,
        "Beacon": 1,
        "StartRelay": 1,
        "LinkBreak": 1,
        "GravityCatch": 2,
        "Reroute": 2,
        "WindowIn": 1,
        "TrimEdge": 2,
        "TrimHome": 1,
        "DebrisPass": 2,
        "Transfer": 1,
        "Join": 1,
        "Reply": 1,
        "Lost": 1,
        "Cut": 2,
        "Calibrate": 1,
        "ReadBoth": 1,
        "ReadInput": 1,
        "ReadEmpty": 1,
        "Hinge": 2,
        "Extract": 2,
        "Arc": 3,
        "Reject": 3,
        "Seat": 3,
        "Power": 1,
        "Tension": 3,
        "Spring": 2,
        "EvaLock": 2,
        "Link": 1,
        "Jettison": 2,
        "Overload": 2,
        "LargeLatch": 3,
        "Alert": 1,
        "PhaseLock": 1,
        "Ignite": 1,
        "Dock": 1,
        "Chute": 2,
        "HissOff": 2,
    }
    for name, count in {**{key: v[-1] for key, v in HITS.items()}, **extra}.items():
        for i in range(count):
            write(name, i, gesture(name, Take(name, i)), False)
    for name in LOOPS:
        write(name, 0, loop(name, Take(name, 0)), True)
    print(f"{len(list(BANK.glob('*.wav')))} clips in {BANK}")
