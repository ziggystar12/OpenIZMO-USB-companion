# OpenIZMO sound effects

`OpenIzmoSounds.knzf` contains six original cues synthesized locally for OpenIZMO from mathematical waveforms. Windows and macOS use the same bank for both figures.

| File | Cue | Length | Peak |
| --- | --- | --- | --- |
| `start.wav` | Sparkling ascending toy bells | 1.60 s | −8 dBFS |
| `key.wav` | Sharp mechanical key clack | 52 ms | −11 dBFS |
| `space.wav` | Deeper spacebar stroke | 72 ms | −10 dBFS |
| `return.wav` | Bright typewriter carriage bell | 220 ms | −8 dBFS |
| `idle.wav` | A curious, bouncing chime | 1.10 s | −10 dBFS |
| `end.wav` | Gentle descending bells | 1.30 s | −9 dBFS |

## Typewriter synthesis

`GenerateTypingSounds.mjs` renders the key and spacebar with short resonances, seeded noise, and staggered impacts. Return starts with a single metallic bell strike whose higher partials decay faster than the main ring. The generator preserves the existing startup, idle, and ending WAVs byte for byte. From the repository root, use Node.js to rebuild the bank in a scratch directory.

```powershell
$scratch = 'D:/BuildWork/Temp/openizmo-audio-rebuild'
New-Item -ItemType Directory -Path $scratch -Force | Out-Null
node Bench/Assets/GenerateTypingSounds.mjs Bench/Assets/OpenIzmoSounds.knzf "$scratch/OpenIzmoSounds.knzf"
Get-FileHash -Algorithm SHA256 -LiteralPath "$scratch/OpenIzmoSounds.knzf"
```

## Chime synthesis

Render mono 44.1 kHz, 16-bit PCM. For a bell strike at time `t`, mix the following sine partials relative to its base frequency and decay constant. Apply an attack envelope of `1 - exp(-t / 0.0028)` and exponential decay for each partial.

| Frequency ratio | Gain | Decay multiplier |
| --- | --- | --- |
| 1.000 | 0.760 | 1.00 |
| 1.004 | 0.120 | 0.86 |
| 2.006 | 0.240 | 0.54 |
| 3.210 | 0.130 | 0.29 |
| 4.170 | 0.044 | 0.14 |

Each bell entry gives `(onset in seconds, frequency in Hz, amplitude, decay in seconds)`.

- Startup uses `(0, 587.33, .69, .29)`, `(.11, 739.99, .69, .31)`, `(.25, 987.77, .75, .32)`, `(.43, 1174.66, .69, .33)`, and `(.51, 1760, .12, .15)`.
- Idle uses `(0, 493.88, .68, .21)`, `(.18, 369.99, .62, .22)`, `(.37, 622.25, .79, .24)`, and `(.52, 739.99, .28, .12)`.
- Ending uses `(0, 783.99, .48, .24)`, `(.16, 622.25, .58, .27)`, and `(.34, 493.88, .76, .31)`.
Mix reflections at 29, 47, and 68 ms at gains of .085, .067, and .036. Subtract a one-pole low-pass estimate with coefficient .00285 to remove DC. Apply a 45 ms linear tail fade, normalize to the listed peak, and round to signed 16-bit samples. These steps were run using Python 3.12 and its standard library.

## KNZF layout

The final four bytes are the little-endian offset of the ASCII filename list. Read the filenames from that offset up to the final four bytes, with CRLF line endings. For each filename, the corresponding eight-byte entry in the leading index gives the little-endian offset and length of its complete WAV. The WAV bytes themselves follow the index in the table order above. All six cues are mono 44.1 kHz, 16-bit PCM.

The source bank SHA-256 is `f86cfd2908b47d2e04c70dacd7db77a9ff02990560acd5a433aac1deff6afdb2`.
