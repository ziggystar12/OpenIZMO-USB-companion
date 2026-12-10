# OpenIZMO sound effects

`OpenIzmoSounds.knzf` contains four original cues synthesized locally for OpenIZMO from mathematical waveforms. The same cues can accompany either figure.

| File | Cue | Length | Peak |
| --- | --- | --- | --- |
| `start.wav` | Sparkling ascending toy bells | 1.60 s | −8 dBFS |
| `key.wav` | Soft, pitched pop with a short bell accent | 0.40 s | −12 dBFS |
| `idle.wav` | A curious, bouncing chime | 1.10 s | −10 dBFS |
| `end.wav` | Gentle descending bells | 1.30 s | −9 dBFS |

## Synthesis and packaging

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
- The pop sweeps from 660 to 315 Hz with a 22 ms exponential glide, a 1.7 ms attack, and 49 ms decay. Mix the fundamental at .84 with its second harmonic at .19 and 23 ms extra decay. Add `(.014, 1174.66, .16, .045)` as the bell accent.

Mix reflections at 29, 47, and 68 ms at gains of .085, .067, and .036. Subtract a one-pole low-pass estimate with coefficient .00285 to remove DC. Apply a 45 ms linear tail fade, normalize to the listed peak, and round to signed 16-bit samples. These steps were run using Python 3.12 and its standard library.

Pack the four WAVs in the table order. Use a leading index of little-endian 32-bit WAV offset and length pairs, followed by the WAV bytes, an ASCII filename list with CRLF endings, and the little-endian 32-bit offset of the filename list. The source bank SHA-256 is `8947d4d84b4afd5772b353e6cf8baac5235f608aaf2db43caf4408e5fabc773a`.
