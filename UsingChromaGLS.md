# Using ChromaGLS

[Project overview](README.md) | [Color and bloom guide](README-Colors.md)

ChromaGLS adds custom RGBA colors, independent strobe colors, RGB/HSV transitions, and per-light color distributions to GLS lighting. You still choose lights with the normal GLS event-box filters.

- [Mapping and property reference](#mapping)
- [Color distributions](#color-and-brightness-distributions-colordistributions--strobecolordistributions)
- [Spectral distributions](#spectraldistributions)
- [Strobes](#strobes)
- [Transitions and easing](#transitions-and-easing)
- [Compatibility](#compatibility)
- [Integer easing IDs](#integer-easing-ids)
- [Troubleshooting](#troubleshooting)

## Mapping

Put custom color properties in each GLS color event's `customData` inside the V3 `lightColorEventBoxGroups` array. Color-distribution arrays may also go on the enclosing color event box.

Use a ChroMapper build that includes the extensions you want to author and preview. Not every published stable build includes the GLS color-distribution, easing, or pulse-width controls. You can also edit JSON directly.

For right now your map will need to be converted to V3 map format. ChroMapper gives you a button in the pause screen to easily convert V4 to V3. With the new BeatToTheFuture mod, you will not lose any data when doing this anymore, and can continue to use V4 walls and VNJS events in V3 while using ChromaGLS, Vivify, Noodle, Chroma Environment Enhancements etc.

See the [demo](https://youtu.be/3hOmEZGkvDM) and [example maps](TestMaps).

### Declare the Map's Suggestion

Add **ChromaGLS** to the difficulty's suggestions when your lighting uses it (ChroMapper will do this for you already). For an `Info.dat` using underscore-prefixed difficulty metadata, merge this into the selected difficulty entry:

```json
{
  "_customData": {
    "_suggestions": ["ChromaGLS"]
  }
}
```

### Property Reference

All properties below belong to color-event `customData` unless noted otherwise.

| Property | Value | Purpose / default |
|---|---|---|
| `color` | `[r,g,b]` or `[r,g,b,a]` | Normal RGBA endpoint. Omitting the property uses the environment color; omitted alpha is `1`. |
| `strobeColor` | `[r,g,b]` or `[r,g,b,a]` | Strobe RGBA endpoint. Falls back to normal color; omitted alpha is `1`. |
| `colorDistributions` | Array of instruction strings | Spatial normal-color/alpha offsets, on the box, event, or both. |
| `strobeColorDistributions` | Array of instruction strings | Independent spatial strobe-color/alpha offsets, on the box, event, or both. |
| `spectralDistributions` | Array of instruction strings | Audio-driven color, brightness, translation, rotation, and FloatFX offsets on the box, event, or both. Available in the ChroMapper Catmull preview. |
| `easing` | Abbreviation or integer `1`–`30`, `98`–`99`, `100`–`102` | Incoming transition easing, including `Cat` and `CatS`. Omitted/invalid values leave native timing in place. |
| `colorEasing` | Abbreviation or integer `0`–`30`, `98`–`99`, `100`–`102` | Incoming normal RGB curve, including `Cat` and `CatS`. Defaults to the interval easing. |
| `strobeColorEasing` | Abbreviation or integer `0`–`30`, `98`–`99`, `100`–`102` | Incoming strobe RGB curve, including `Cat` and `CatS`. Defaults to the interval easing. |
| `easingType` | `"HSV"` or `"RGB"` | Incoming color interpolation model. Default is RGB. |
| `strobeInterval` | Positive number | Beats per strobe cycle, overriding native `f`. |
| `strobePulseWidth` | Number clamped to `[0,1]` | Normal-phase fraction for hard strobes, or strobe peak position for fades. Default `0.5`. |
| `strobeEasing` | Abbreviation or integer `0`-`30`, `100`-`102` | Active node's pulse fade curve. Default InOutCubic (`IO^3`). Requires `sf: 1` to affect output. |

V3 easing metadata accepts ChroMapper's abbreviations (`L`, `I^2`, `IO^3`, `IOTBk`, `IOBk`, and so on) or the equivalent integers. V3 rotation, translation, and FloatFX nodes also honor `customData.easing`: ChroMapper writes a supported fallback into the native `e` field (`i` for FloatFX), and this metadata selects the actual curve.

V3 supports Catmull-Rom splines for translation, rotation, FloatFX, and color tracks:
- `Cat` (`99`, `splineCatmullRom`) uses the time-paced uniform spline.
- `CatS` (`98`, `splineCatmullRomSmoothed`) preserves that spatial curve and smooths translation speed using a shared distance mapping across the light's axes. For rotation, FloatFX, and colors it behaves like `Cat`.

Both modes use neighboring generated nodes after distributions and holds are resolved, matching ChroMapper. Translation distance tables are prepared when the effect is created, not during playback. The native fallback still applies without ChromaGLS or when it is disabled.

For the practical difference between **RGB**, **alpha**, and **GLS brightness**, read the [color and bloom guide](README-Colors.md). It includes screenshots and recipes for saturated surfaces, white surfaces, and controlled fog bloom.

### Basic Color Example

This V3 difficulty fragment uses an all-lights Division filter. It sets two colors half a beat apart; `f: 0` means this example does not strobe.

```json
{
  "lightColorEventBoxGroups": [
    {
      "b": 10.0,
      "g": 0,
      "e": [
        {
          "f": { "f": 1, "p": 1, "t": 0, "r": 0, "c": 0, "n": 0, "s": 0, "l": 0, "d": 0 },
          "w": 0,
          "d": 1,
          "r": 0,
          "t": 1,
          "b": 0,
          "i": 0,
          "e": [
            {
              "b": 0.0,
              "i": 0,
              "c": 1,
              "s": 1.0,
              "f": 0,
              "customData": {
                "color": [1.0, 0.7, 0.0]
              }
            },
            {
              "b": 0.5,
              "i": 0,
              "c": 1,
              "s": 1.0,
              "f": 0,
              "customData": {
                "color": [1.0, 0.2, 0.0, 0.9]
              }
            }
          ]
        }
      ]
    }
  ]
}
```

### `color` format

- The `color` value is an array of floats: `[r, g, b]` or `[r, g, b, a]`. Components are not clamped; values above `1.0` retain Chroma's HDR color and intensity behavior.
- `color` alpha multiplies the normal GLS brightness without scaling its RGB components. This preserves independent control over emissive color, fog bloom, and bloom whitening.
- If `color` is absent, the event uses its native environment color as usual.
- `strobeColor` is an optional `[r, g, b]` or `[r, g, b, a]` value used while the event is in its strobe phase. Its alpha multiplies the event's `sb` value; when omitted, the normal `color` RGBA is used.
- `strobeColor` is supported on Beat Saber 1.29.1 as well as newer supported versions.

### Color and brightness distributions: `colorDistributions` / `strobeColorDistributions`

Both **ChromaGLS and ChroMapper's GLS color-distribution implementation** support these ordered arrays of strings:

- `customData.colorDistributions` changes the normal color/alpha endpoint.
- `customData.strobeColorDistributions` changes the strobe color/alpha endpoint independently.
- Put either array on a **color event box** to affect its events, on an **individual color event**, or both. These are color-box/color-event extensions, not group-level custom-data keys or rotation/translation/FloatFX instructions.
- Instructions run in array order: **box instructions first, then event instructions**. Event instructions add to the result; they do not replace the box list. Order matters when mixing color models or clamping saturation.

In ChroMapper's Extend preview, an event can replace the held event's entire `colorDistributions` array. Omit the array to inherit it, or use `[]` to clear the event-level distributions. The held event box's distributions still apply.

Each string has the form `targets,offset,easing` or `targets,offset,easing,mode`.

| Field | Meaning |
|---|---|
| `targets` | One or more channel letters from the table below. |
| `offset` | Finite signed **total offset across the selected distribution**, not an increment added once per chunk. |
| `easing` | Spatial easing applied to the selected chunk/light progress. See the abbreviation table below. |
| Optional fourth field `mode` | `l` selects **per affected light** mode. `c`, or omitting the field, selects **per affected chunk** mode. Parsing is case-insensitive. |

The offset applied to each selected light is `offset * easing(progress)`. This is a spatial distribution: it does not change beat distribution, strobe timing, or the event's temporal transition easing.

#### Targets and color semantics

| Target | Meaning | Behavior |
|---|---|---|
| `h` | Hue | Signed turns around the color wheel; `1` is a full turn. Hue wraps cyclically. |
| `s` | HSV saturation | Add the eased offset, then clamp to `[0,1]`. |
| `v` | HSV value / RGB intensity | Add the eased offset; HDR values above `1` remain supported. This is distinct from alpha. |
| `r`, `g`, `b` | Individual RGB channels | Add the eased offset without clamping to `[0,1]`. |
| `f` | Brightness / alpha | Add the eased offset to alpha without scaling RGB; the result subsequently multiplies the phase's GLS light level. |

Combine channels within a model, such as `hs`, `sv`, `rgb`, or `hsvf`. **The first recognized HSV or RGB channel chooses the color model for that instruction.** Channels from the other model are ignored: `rsf` applies red and alpha, while `srf` applies saturation and alpha. Use separate instructions if you want both RGB and HSV operations. `f` is independent of either model.

Hue offsets retain their authored direction and distance. For example, `h,-0.7,L` travels backwards by 70% of a turn; it is **not** shortened into a positive 30% turn by a shortest-path angular interpolation. The eased signed offset is added before wrapping the resulting hue.

#### Default: distribute by affected chunk

Lights in the same selected chunk receive the same color-distribution offset. Skipped chunks do not consume progress. With `N` affected chunks, their progress is `chunkIndex / max(N - 1, 1)`.

For **8 lights, Chunks = 4, Step = 2, Offset = 0**, the box selects physical lights **0, 1, 4, 5**: two selected chunks of two lights. These equivalent V3 filter values are `{"f":2,"p":0,"t":2,"c":4}`.

| Physical light ID | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Selected | Yes | Yes | No | No | Yes | Yes | No | No |
| Chunk progress | 0 | 0 | — | — | 1 | 1 | — | — |
| `h,-0.7,L` hue offset | 0 | 0 | — | — | -0.7 | -0.7 | — | — |

The selected lights therefore receive offsets **`0, 0, -0.7, -0.7`**.

#### Optional `,l`: distribute by affected light

Appending `,l` spreads the color-distribution offset across individual **selected lights**, including different lights within one chunk. With `M` affected lights, progress is `lightIndex / max(M - 1, 1)`.

Using the same 8-light filter:

| Physical light ID | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Per-light progress | 0 | 1/3 | — | — | 2/3 | 1 | — | — |
| `h,-0.7,L,l` hue offset | 0 | -0.233333 | — | — | -0.466667 | -0.7 | — | — |

The selected lights therefore receive offsets **`0, -0.233333, -0.466667, -0.7`**.

In both modes:

- Selection and ordering come from the GLS filter, including reverse, random/seed, limits, and partial chunks; progress is not derived directly from the physical light ID.
- With one selected chunk/light, that mode's progress is `0` rather than dividing by zero. With no selected lights, the box has nothing to affect.
- Excluded lights are **not modified by this box**; they may still be controlled by other events. ChroMapper shows excluded IDs as black in its distribution bands, which is a selection preview, not an instruction to turn those in-game lights off.
- Chunks = 0 uses individual-light chunks, so default chunk and `,l` progress coincide for the same selection.

#### Normal versus strobe brightness

Normal distributions start from the event's authored `color`, or its environment color when absent. Strobe resolution has three cases. An explicit `strobeColor` applies only `strobeColorDistributions` to that explicit base. Without `strobeColor`, valid `strobeColorDistributions` apply only to the **undistributed** main base color. With neither a `strobeColor` override nor strobe distributions, the strobe inherits the fully distributed main color.

After the corresponding distributions, normal alpha multiplies the effective normal GLS brightness (including applicable brightness distribution), and strobe alpha multiplies `sb`. Neither phase's light level is applied to the other phase.

For example, with authored alpha `1`, normal brightness `0.5`, and `f,0.1,L`, the final selected chunk has alpha `(1 + 0.1) * 0.5 = 0.55`. It is **not** `0.5 + 0.1`. With `sb = 0`, an alpha offset still multiplies zero. Omitted authored alpha defaults to `1`.

`v` instead changes RGB intensity. A value offset can produce RGB above `1` while `f` independently changes alpha, preserving Chroma's distinct surface/fog/bloom behavior. See [the color guide](README-Colors.md) for examples of those renderer differences.

#### Spatial easing abbreviations

Catmull-Rom (`Cat` and `CatS`) uses neighboring events and is available only for [event transitions](#transitions-and-easing).

| Family | In | Out | In/out |
|---|---|---|---|
| Quadratic | `I^2` | `O^2` | `IO^2` |
| Cubic | `I^3` | `O^3` | `IO^3` |
| Quartic | `I^4` | `O^4` | `IO^4` |
| Quintic | `I^5` | `O^5` | `IO^5` |
| Sine | `ISn` | `OSn` | `IOSn` |
| Exponential | `IEx` | `OEx` | `IOEx` |
| Circular | `ICr` | `OCr` | `IOCr` |
| Back | `IBk` | `OBk` | `IOTBk` |
| Elastic | `IEl` | `OEl` | `IOTEl` |
| Bounce | `IBo` | `OBo` | `IOTBo` |

Also supported: `L` (linear), `N` (step), and Beat Saber InOut variants `IOBk`, `IOEl`, and `IOBo`. Abbreviations are case-insensitive. Full names such as `easeLinear`, `easeInQuad`, `easeInOutQuint`, and `easeBeatSaberInOutBack` are accepted.

#### Example: box and event distributions

This is one V3 color event box inside a group's `e` array. The filter selects lights 0, 1, 4, 5 in an eight-light group. The box applies chunk-based hue and alpha distributions; its event adds per-light saturation/value distributions. Strobe hue/saturation and HDR value are distributed independently by light.

```json
{
  "f": { "f": 2, "p": 0, "t": 2, "r": 0, "c": 4, "n": 0, "s": 0, "l": 0, "d": 0 },
  "w": 0,
  "d": 1,
  "r": 0,
  "t": 1,
  "b": 0,
  "i": 0,
  "customData": {
    "colorDistributions": ["h,-0.2,IO^5", "f,0.1,I^2"]
  },
  "e": [
    {
      "b": 0,
      "i": 0,
      "c": 0,
      "s": 0.5,
      "f": 1,
      "sb": 1,
      "sf": 1,
      "customData": {
        "color": [0.179, 1, 0],
        "strobeColor": [0.969, 0, 0.941],
        "colorDistributions": ["sv,0.3,L,l"],
        "strobeColorDistributions": ["hs,0.4,L,l", "v,2,L,l"]
      }
    }
  ]
}
```

### `spectralDistributions`

In ChroMapper, the GLS color toolbar's distribution button shows counts for Color, Strobe Color, and Spectral Distributions in that order. Open **Spectral Distribution** from that picker for color events, use **Spectrals** on rotation, translation, and FloatFX event controls, or use **Spectral Distribution** in the event box panel. Use **Apply Properties** to apply the current placement settings to selected events. Hue scales are displayed in degrees and stored in turns.

Choose **Input Type** at the top of an expanded distribution. The preview shows the current playhead, the preceding half beat, and the following three beats. With an event box or event selected, **In** shows the response for each light after smoothing, threshold, response curve, and decay. **Out** multiplies that response by the selected tab's output scale before applying the offset. Hover over a row to see its light ID and, for Pitch and Bass, its mapped frequency band. The frequency picker still shows the native audio bins so you can choose a range. **Out** and **All Out** show only the time and lights controlled by the selected event box or event. Rotation and translation use the visible minimum and maximum within that selection.

Enter **Start** and **End** in Hz. The map stores the corresponding normalized positions. Use the waveform button by **Pitch Range** to drag across the input's full frequency range, then click its midpoint frequency. The waveform button by **Curve** changes just the midpoint of the current range. Waveform spans 20–60 Hz, Pitch Strobe and Peak span 20–120 Hz, Bass spans 20–200 Hz, and Pitch and Volume span 20 Hz–20 kHz.

Check **Flip** below **End (Hz)** to reverse how the input maps to the selected lights or chunks. For Pitch, Bass, and Waveform, **In**, **Out**, and **All Out** put high frequencies at the top and low frequencies at the bottom. Flipping the selected tab reverses the light IDs in those views. Pitch Strobe, Peak, and Volume keep their light ID row order.

In the color output views, **Peak Scaled from** shows the highest visible RGB channel after accounting for Brightness below 100, with a minimum of 1.0. High RGB values can keep a light visible even at low Brightness. Brightness above 100 still blends toward white like the ribbons. Hover readouts show the raw output values.

Translation and rotation color the final position or angle on the selected axis across the visible minimum and maximum. A constant value uses the middle of the palette. The legend and hover readout show the final values, with rotation in degrees.

Put `spectralDistributions` in the `customData` of a GLS color, translation, rotation, or FloatFX event box, an individual event, or both. With Chroma/ChromaGLS emulation enabled, ChroMapper analyzes the song automatically when the map uses this property. The full lightshow and GLS color ribbons use the same song-time signal when playing or scrubbing. Disabling emulation turns off Spectrals and ChromaGLS color distributions in both previews. This section describes the ChroMapper implementation.

ChroMapper prepares compact Pitch and Pitch Strobe data from the decoded song on a background worker, within an in-memory budget. Other inputs and analysis outside that budget use on-demand blocks. When you scrub, the worker prioritizes the latest position and the smoothing and decay history needed there. The scene applies the destination lighting together once it is ready. Playback waits for that lighting and a short lookahead, and holds the playhead and audio if that buffer runs low. Ribbons update independently as their visible samples become available.

```text
[targets,]offsetScaleBottom,offsetScaleTop,[thresholdBottom[,thresholdTop[,scaleCurve]],]distributionSource,inputBottom,inputTop,inputLog,smoothing[,smoothingDirection[,smoothingMode]][,decayRate[,decayCurve]][,lightMode][,order]
```

| Field | Meaning |
|---|---|
| `targets` | The color distribution channels `h`, `s`, `v`, `r`, `g`, `b`, and `f`. Multi-channel instructions use the same first-model rule as color distributions. `v` can raise HSV value above 1 for HDR color. `f` adds directly to the rendered light level and can light a dark event. Color defaults to `f` when the field is omitted. Translation, rotation, and FloatFX ignore this field. |
| `offsetScaleBottom`, `offsetScaleTop` | Signed offsets at full signal strength. The scale changes linearly from the first bucket to the last. A single bucket uses the bottom scale. |
| `thresholdBottom`, `thresholdTop` | Sensitivity from `0` to `1`, interpolated across buckets like the offset scales. Each defaults to `0.95`. The noise floor is `1 − threshold`. `1` passes the full signal, `0.5` gates the lower half, and `0` mutes the input. The signal above the floor scales from zero at the floor to one at full strength. |
| `scaleCurve` | Positive response exponent. `1` (default) is linear, `0.5` brings in quiet signals faster once they pass the threshold, and `2` makes the loudest hits stand out. The curve preserves the full-strength offset. |
| `distributionSource` | `p` / `pitch` measures broadband energy in each band. `v` / `volume` groups spectral peaks by amplitude and returns their pitch. `w` / `pitchstrobe` follows the positive half-cycle of each band. The original `waveform` token still means Pitch Strobe. `u` / `basswaveform` is the experimental signed PCM Waveform mode. `b` / `bass` measures narrow bass-band energy. `k` / `peak` follows the strongest resolved bass tone and crossfades its strength across neighboring buckets. |
| `inputBottom`, `inputTop` | Increasing positions in `[0,1]`. Pitch and Volume span 20 Hz to 20 kHz. Bass spans 20 Hz to 200 Hz. Pitch Strobe and Peak span 20 Hz to 120 Hz. Waveform spans 20 Hz to 60 Hz. For Volume these bounds select and normalize the output pitches. The other sources divide the selected pitch range into one band per affected chunk or element. |
| `inputLog` | Use positive values for the original pitch curve. Start with `1`, then try values between `0.5` and `3`. The graphical picker stores a negative value between `-1` and `0`. Its magnitude is the midpoint's fractional position on the selected logarithmic range, whose endpoints use the `inputLog = 1` scale. |
| `smoothing` | Window length in **seconds**. `0` reads the current sample. `0.25` uses a quarter-second window regardless of BPM. Waveform always uses the current sample. |
| `smoothingDirection` | `f` / `forward` looks ahead, `b` / `back` looks behind, and `c` / `centered` spans both sides. Default `c`. The window includes the current sample and is clipped at the song boundaries. |
| `smoothingMode` | `@` / `avg` averages samples, `-` / `min` takes the minimum, `+` / `max` takes the maximum, and `%` / `median` takes the median. Default `@`. |
| `lightMode` | `c` assigns one bucket to each selected chunk. `l` assigns one bucket to each selected element. Default `c`. Both follow the box's filter, reverse order, random seed, and limits. |
| `decayRate` | Pitch, Volume, Bass, and Peak release time in seconds for input strength to fall from `0.25` to zero. Release time is proportional to peak strength. A peak at `0.125` takes half the specified time and a peak at `1.0` takes four times as long. `0` disables decay and is the default. |
| `decayCurve` | Positive release exponent. `1` is linear and is the default. `2` falls faster just after the peak and has a softer tail. `0.5` holds more of the peak at first and drops faster at the end. |
| `order` | Append uppercase `F` to reverse the bucket assignment within the box's selection. The first selected light or chunk gets the last bucket and its scale and threshold. Omit the flag for normal order. Explicit `N` also means normal. |

Pitch and Volume use `20 × 1000^(x^inputLog)` Hz. Bass uses `20 × 10^(x^inputLog)` Hz. Pitch Strobe and Peak use `20 × 6^(x^inputLog)` Hz. Waveform uses `20 × 3^(x^inputLog)` Hz. With `inputLog = 1`, each octave spans the same number of buckets. The midpoints are about 632 Hz for Pitch and Volume, 63 Hz for Bass, 49 Hz for Pitch Strobe and Peak, and 35 Hz for Waveform.

Pitch measures 24 bands per octave across 20 Hz–20 kHz, including a partial band at the top. ChroMapper uses longer Hann windows for lower frequencies so nearby bass tones can resolve into different bands. At 48 kHz, the FFT inputs to the bands are about 0.37 Hz apart below 80 Hz, 1.46 Hz apart from 80–320 Hz, and 11.72 Hz apart above 320 Hz. The corresponding windows are about 2.73 s, 683 ms, and 85 ms. Pitch updates on the 240 Hz timeline. Below 320 Hz, ChroMapper measures relative band levels at 60 Hz and interpolates them, then uses the short FFT's 240 Hz energy envelope for the total bass level. This keeps attacks and releases sharp while the long windows resolve nearby pitches.

The box filter still determines the number of output buckets. ChroMapper reads each bucket's requested frequency interval from the shared analysis. Very narrow ranges or extreme `inputLog` values can put several outputs inside one analysis band. A full-level sine reads about 1 in Pitch when the output range captures the full tone.

Pitch Strobe uses the same 24-band-per-octave spacing over 20–120 Hz. It takes a signed measurement at every 240 Hz frame and sums the signed bands before taking the positive half-cycle. Bass uses the same low-frequency analysis over 20–200 Hz.

Waveform filters the song's mono PCM once per shared block and preserves both halves of each bass cycle. The strongest detected tone in 20–60 Hz routes that signed sample to the two closest bucket centers. At the midpoint, each gets half. A peak outside the selected range produces no offset. Sensitivity and response curve act on the sample's magnitude before the handoff, and polarity is kept. **In** shows negative samples in cyan. For per-light translation with up to 10 local units of swing, try `"10,10,1,1,1,u,0,1,1,0,c,@,0,1,l"`. Waveform is a ChroMapper prototype.

Volume estimates the amplitude and frequency of peaks using the refined bands below 320 Hz and the broadband FFT above that. It divides amplitude `[0,1]` into equal buckets, and returns the highest in-range pitch in each bucket. An empty bucket returns zero. The returned pitch is normalized across the selected logarithmic pitch range. For example, a peak with volume `0.7` at pitch position `0.3` in the selected range sends `0.3` to the bucket containing `0.7` before applying smoothing, threshold, curve, decay, and scale. With ten buckets, this is the eighth bucket, covering `[0.7,0.8)`. The last bucket includes full volume. Try `"f,1,1,1,1,v,0.2,0.8,1,0,c,@,l"` for per-light brightness. The source slot holds `v` for Volume. A `v` in the targets slot still selects HSV value.

Peak uses phase changes between existing 240 Hz FFT frames to estimate a tone between bins. It shares that tone's strength between the two bucket centers it falls between. Use it for an isolated pitched sweep. When several bass tones compete, the selected peak can jump as their strengths cross. A peak outside the selected range contributes zero. For 16 selected lights sweeping across 20–40 Hz, use `"f,1,1,k,0,0.3868528,1,0,c,@,l"`. For simultaneous bass energy across the same range use `"f,1,1,b,0,0.30103,1,0,c,@,l"`.

Pitch and Bass share the octave analysis. ChroMapper generates Pitch Strobe, Peak, and Waveform data on demand. All bindings sample their own frequency edges, including when they use different `inputLog` values.

Pitch, Bass, Pitch Strobe, and Peak use 2× amplitude gain for their response. A measured level of 0.5 reaches full strength, and with the default `0.95` threshold the response starts above a measured level of 0.025. Waveform uses the level of the filtered PCM directly. Peak caps the tone's strength before sharing it between neighboring buckets. Volume uses normalized pitch for its response.

Thresholds and the response curve apply to all sources. ChroMapper applies the threshold to the smoothed, normalized response input, then raises the remaining strength to `scaleCurve`. For example, a measured Pitch level of 0.375 becomes 0.75 after gain. A `0.5` threshold rescales that to 0.5, and curve `2` gives 0.25. Enter `1,1` before the source to pass the quietest samples. Empty slots use defaults, so `,,,2,p,` after the top scale selects a quadratic curve with default thresholds. Extra numbers after `scaleCurve` and before the source are reserved and ignored. The same applies to extra numbers after `decayCurve` and before the trailing `c` or `l`.

Peak decay follows the shaped signal. A sample above the falling peak takes effect immediately and starts a new release. The envelope keeps falling until the incoming signal takes over or the envelope reaches zero. Set smoothing to `0` for the sharpest attack. The signed offset scale is applied after the envelope, so a negative offset returns toward the base value as the peak falls. Pitch Strobe and Waveform skip peak decay. After smoothing mode, the two optional numbers are decay rate and curve. An optional trailing `l` or `c` selects light or chunk mode. An example ending in `,c,@,0.24,2,l` gives each affected light a curved 240 ms release from a quarter-strength peak. ChroMapper bakes each track in song time and reads the same values during backward seeks. Matching transitions carry the release through the handoff when their smoothing direction and mode are the same.

Box and event offsets add to the resolved GLS output. Translation offsets are measured in local position units, with the sign following the environment's mirroring of the selected GLS axis. Rotation adds degrees along the selected axis before the environment's mirroring. FloatFX adds to the value the effect receives. A trigger-only FloatFX samples at the time the trigger is evaluated. Continuous FloatFX updates while the spectral binding is active.

With no previous event for the light or controlled axis, an Interpolate event starts its spectral offset at its own timestamp. Otherwise, an incoming transition contributes to the selected event's preview from the previous event on that light and axis, including when the bindings are on two different event boxes. Red lines in the mapped **In**, **Out**, and **All Out** plots mark the start and end of the selected event or box.

During a color Interpolate transition, the outgoing event's `strobeEasing` controls how the binding changes and defaults to InOutCubic. Translation, rotation, and FloatFX use the incoming event's easing. Scale, thresholds, response curve, input endpoints, `inputLog`, smoothing length, and both decay fields can ease. Instructions pair in order within each scope by target channels (color only), source, and light mode. A binding that appears or disappears uses its existing settings throughout the fade, with the output scales easing from or to zero. Direction and smoothing mode switch at the next event. When they match across transitions, a smoothing window crossing the handoff reads the band in use at each sample. Instant holds the previous settings up to the event. For each element, Extend inherits the previous event-level `spectralDistributions` array if it is omitted, replaces it if supplied, and clears it if it is `[]`. The held event box's Spectrals still apply, and `colorDistributions` is resolved independently.

```json
{
  "customData": {
    "spectralDistributions": [
      "f,2,0.5,p,0,1,2,0.08,c,@,l",
      "h,0.4,0.1,p,0,1,2,0.08,c,@,l"
    ]
  }
}
```

The bottom light gains up to 2 brightness and 0.4 hue turns. The top light gains up to 0.5 brightness and 0.1 hue turns. For a single selected chunk that flashes with the full 20–120 Hz Pitch Strobe range, use `"f,2,2,w,0,1,1,0"`. Set its input bounds to `0.75,1` to select about 77–120 Hz with `inputLog = 1`. On a translation box for the same lights and axis, use `"-0.8,-0.8,w,0,1,1,0"` to add up to −0.8 local units at the same Pitch Strobe peaks.

## Strobes

A strobe alternates between the event's **normal** and **strobe** endpoints. Native V3 `s` sets normal brightness, `sb` sets strobe brightness, `sf: 0` switches sharply, and `sf: 1` fades between the endpoints. Custom color alpha multiplies the corresponding brightness.

`strobeColor` can be RGB or RGBA, just like `color`. Omitting it uses the normal color, including alpha. When using independent strobe distributions, their fallback starts from the undistributed normal color so the normal distribution does not get applied twice.

### `strobeInterval`

Add `strobeInterval` inside the event's `customData` to override the native `f` strobe frequency with a continuous beats-per-strobe-cycle value.

- `strobeInterval` is a positive float measured in beats per strobe cycle (e.g. `0.5` = two strobe cycles per beat, `1.0` = one cycle per beat, `2.0` = one cycle every two beats).
- When present, the runtime strobe frequency is computed from `1 / (strobeInterval * oneBeatDuration)` and replaces the integer `f` frequency.
- It supports the same transitions as native strobe: if the next transition event affecting that light has a `strobeInterval`, the strobe frequency tweens between them. If an endpoint has no `strobeInterval`, its native `f` value is used.
- The beats-to-seconds conversion uses the BPM when the event starts. Frequency, rather than the authored interval value, is interpolated during a transition.
- A positive `strobeInterval` can enable strobing even with native `f: 0`. Zero or a negative interval does not override native frequency.
- Use it with `strobeColor`, `sb`, and `sf` to control both the color and timing of a custom strobe.

### `strobePulseWidth`

Set `customData.strobePulseWidth` on a GLS color event. It is a **fraction of one cycle**, not a duration in beats or seconds. Numeric values are clamped to `[0,1]`; the default is `0.5`. ChroMapper's pulse-width control removes the property when set to that default.

- With `sf: 0`, the normal color/brightness lasts for this fraction of the cycle, followed by the strobe color/brightness. `0.9` means 90% normal and 10% strobe. `0` stays on the strobe endpoint; `1` stays on the normal endpoint.
- With `sf: 1`, the blend reaches the strobe endpoint at this fraction, then returns to normal. `strobeEasing` controls the rising curve; the falling curve is its vertical reflection. At `0`, only the falling curve remains; at `1`, only the rising curve remains, with an instantaneous reset each cycle.
- During a transition, width interpolates linearly from the active node's width to the next node's width on that light. It follows elapsed transition time, **not** `easing`, `colorEasing`, or `strobeEasing`. An omitted endpoint uses `0.5`.
- Before an Instant node, the active width holds until that node starts. An Extend node inherits the previous width for that light.
- It does not change frequency or enable strobing by itself. It works with native `f` or custom `strobeInterval` and can be the event's only custom-data property.

| Width | Hard strobe (`sf: 0`) | Faded strobe (`sf: 1`) |
|---:|---|---|
| `0.2` | 20% normal, 80% strobe | Reach the strobe endpoint at 20%, then return over 80%. |
| `0.5` | Equal normal/strobe phases | Reach the strobe endpoint halfway through. |
| `0.9` | 90% normal, 10% strobe | Reach the strobe endpoint at 90%, then return over 10%. |

The width describes the **normal** portion of a hard strobe. If your strobe endpoint is dark, `0.9` produces a brief dark gap, not a brief bright flash.

```json
{
  "customData": { "strobePulseWidth": 0.9 }
}
```

### `strobeEasing`

`strobeEasing` selects the fade **within each strobe cycle** for `sf: 1` and the transition between color spectral bindings. It uses an [integer easing ID](#integer-easing-ids).

- Missing or invalid values use InOutCubic (`9`).
- An explicit `0` means Linear. It is not the same as omitting the property.
- The active node supplies the curve, including on Instant nodes. Extend nodes inherit it.
- The rising half applies the selected curve from normal to strobe. The return half uses `1 - easing(returnProgress)`, a vertical reflection of that same curve.
- `strobePulseWidth` determines where the rise ends and the return begins. It does not change which easing curve is used.

For example, `strobeEasing: 7` uses InCubic to approach the strobe endpoint, then its vertically reflected return. Use `strobeEasing: 0` for a straight rise and return even while colors transition with another easing.

### Example: Asymmetric Faded Strobe

This is a color event inside a V3 color event box. It fades from green at normal brightness to dim magenta and back once per beat. The magenta endpoint is reached at 20% of each cycle, followed by an 80% return.

```json
{
  "b": 0,
  "i": 0,
  "c": 0,
  "s": 1,
  "f": 0,
  "sb": 0.2,
  "sf": 1,
  "customData": {
    "color": [0, 1, 0.2, 1],
    "strobeColor": [1, 0, 1, 1],
    "strobeInterval": 1,
    "strobePulseWidth": 0.2,
    "strobeEasing": 0
  }
}
```

Here `strobeInterval` supplies the frequency despite `f: 0`. Change `sf` to `0` for a hard strobe with the same 20% normal / 80% strobe split.

## Transitions and Easing

GLS transitions are **per light**. The next event selected for a light supplies its destination, even when it comes from another box in the group. Place incoming transition properties on that destination node, not on the source.

V3 color-event `i` is the transition type: `0` Instant, `1` Interpolate, `2` Extend. It is **not an easing ID**.

### Independent Easing Tracks

| Property on the destination node | Controls |
|---|---|
| `easing` | Overall incoming interval progress, including brightness/alpha. |
| `colorEasing` | Normal RGB interpolation only. |
| `strobeColorEasing` | Strobe RGB interpolation only. |
| `easingType` | RGB or shortest-path HSV interpolation for the color tracks. |

`colorEasing` and `strobeColorEasing` fall back to the interval easing when omitted. Explicit `0` forces a linear RGB transition even if the interval is eased. Their curves do not retime the strobe clock, and alpha still follows the interval easing.

All three incoming easing properties accept `Cat` and `CatS` in V3.

`strobeEasing` is different: it belongs to the **active** node and controls its pulse fades. Pulse width interpolates in uneased time, independently of all three color/interval curves.

For example, this destination node starts four beats after the box:

```json
{
  "b": 4,
  "i": 1,
  "c": 0,
  "s": 0.8,
  "f": 2,
  "sb": 0.2,
  "sf": 1,
  "customData": {
    "color": [0, 0.2, 1, 1],
    "strobeColor": [1, 1, 0, 1],
    "easing": 6,
    "colorEasing": 0,
    "strobeColorEasing": 5,
    "easingType": "HSV",
    "strobePulseWidth": 0.8,
    "strobeEasing": 7
  }
}
```

The incoming interval uses InOutSine (`6`), normal color uses Linear (`0`), and strobe color uses OutSine (`5`). The width moves linearly toward `0.8`. The new `strobeEasing: 7` takes effect when this node becomes active, not during its predecessor's pulses.

### RGB and HSV

`easingType: "HSV"` interpolates hue around the shortest path on the color wheel, with saturation and value interpolated separately. Omit it, or use `"RGB"`, for direct RGB interpolation. The value is case-sensitive: use uppercase `"HSV"`.

During that interval, HSV applies to both endpoint color tracks and their faded strobe blend. Alpha remains separate. Temporal HSV transitions take the shortest hue path; spatial `h` distributions instead preserve the full signed offset you authored.

### Instant and Extend Nodes

- Instant nodes do not request an incoming color interpolation. Their node state, such as `strobeEasing` and pulse width, still applies when they become active.
- Extend nodes inherit the previous event's colors, distributions, strobe interval, pulse width, and pulse easing **for each affected light**, including across boxes.
- Incoming `easing`, `colorEasing`, `strobeColorEasing`, and `easingType` do not inherit from the predecessor. Author those on the Extend node when you want to ease into its inherited endpoint.
- When a strobe transitions to a non-strobing event, both phases converge on the destination's normal RGBA instead of leaving a separate strobe color behind.

## Unlocking Translation and Rotation Axes

A GLS light group can use an unwired translation or rotation axis with ChromaGLS. Just use the axis that normally would be disabled by setting `"a"` to axis integer that would normally be illegal for this group, and make sure you have ChromaGLS in your suggestions or requirements. ChroMapper will let you do this natively, any axis with rainbow lane text is a ChromaGLS unlocked axis.
Warning: If you use an unlocked axis and somebody plays your map without ChromaGLS installed, the entire event group box will be ignored by the base game when it contains an "invalid" axis for that group. Event Group Boxes which do not contain the unlocked axis will continue to work normally in the unmodded game.

## Compatibility

### Forward-Port Compatibility

ChromaGLS depends on BeatToTheFuture for V4-to-V3 compatibility and cross-version Chroma ring propagation correction. With **Correct Chroma Ring Prop** enabled, BeatToTheFuture compares the map's original BeatSaver publication date with the Beat Saber 1.42.1 cutoff:

- Pre-1.42.1 games multiply newer maps' `prop`/`_prop` by `1.6666667`.
- 1.42.1+ games multiply older maps' `prop`/`_prop` by `0.6`.
- Matching eras, disabled correction, and unknown publication dates are unchanged; on pre-1.42.1 games, WIP maps are assumed to use current ChroMapper behavior and receive `1.6666667`.

Maps authored with the old propagation behavior can override a newer publication date in the selected difficulty (level or beatmap-file custom data is also accepted):

```json
{
  "_customData": {
    "_mappedForOldRingPropogationSpeed": true
  }
}
```

Use `mappedForOldRingPropogationSpeed` without the leading underscore for the V3 convention. The spelling `Propogation` is part of the property name.

ChromaGLS remains responsible for GLS colors, GLS compatibility, and Chroma ring `customData`, including The Second's precise ring-position controls.

### Beat Saber 1.29.1 Compatibility

Beat Saber 1.29.1's GLS implementation does not expose the newer strobe light level and strobe fade behavior. ChromaGLS backports that behavior for 1.29.1, so V3 GLS color events can use the saved `sb` strobe brightness and `sf` strobe fade values instead of always strobing to the legacy off color.

### The Second's Ring Positions

For The Second's ring-position Basic Events, `customData.step` accepts a fractional position scalar instead of the native integer `i` distance. It scales the environment's normal ring step size and bypasses the integer clamp:

```json
{
  "customData": {
    "step": 0.5
  }
}
```

Merge this into the appropriate ring-position event, not a GLS color event. Without `step`, native integer positioning is unchanged. The Second keeps its next-event tween timing; this is not a ring-speed control.

## Integer Easing IDs

These GLS properties accept integer easing IDs:

- Color-event `customData.easing`: `1`–`30`, `98`–`99`, `100`–`102` for the incoming transition.
- Color-event `customData.colorEasing` and `customData.strobeColorEasing`: `0`–`30`, `98`–`99`, `100`–`102` for normal RGB and strobe RGB transitions, respectively.
- Color-event `customData.strobeEasing`: `0`–`30`, `100`–`102` for the strobe fade curve.
- V3 rotation, translation, and FloatFX event `customData.easing` also accept the spline IDs. Write the spline in `customData` and keep a supported game easing in the native field.
- Native V3 event-box `i`: brightness, rotation, translation, or FloatFX distribution easing. Native V3 rotation/translation event `e` and FloatFX event `i`: transition easing. The V3 color-event `i` is a transition type, not an easing ID.
- Native V4 event-box `e` and color/rotation/translation/FloatFX event `e`: distribution and transition easing, respectively.

| Integer | Easing |
|---:|---|
| `-1` | None (native fields only) |
| `0` | Linear |
| `1` | InQuad |
| `2` | OutQuad |
| `3` | InOutQuad |
| `4` | InSine |
| `5` | OutSine |
| `6` | InOutSine |
| `7` | InCubic |
| `8` | OutCubic |
| `9` | InOutCubic |
| `10` | InQuart |
| `11` | OutQuart |
| `12` | InOutQuart |
| `13` | InQuint |
| `14` | OutQuint |
| `15` | InOutQuint |
| `16` | InExpo |
| `17` | OutExpo |
| `18` | InOutExpo |
| `19` | InCirc |
| `20` | OutCirc |
| `21` | InOutCirc |
| `22` | InBack |
| `23` | OutBack |
| `24` | InOutBack |
| `25` | InElastic |
| `26` | OutElastic |
| `27` | InOutElastic |
| `28` | InBounce |
| `29` | OutBounce |
| `30` | InOutBounce |
| `98` | Catmull-Rom with smoothed translation speed (`CatS`) |
| `99` | Time-paced Catmull-Rom (`Cat`) |
| `100` | BeatSaberInOutBack |
| `101` | BeatSaberInOutElastic |
| `102` | BeatSaberInOutBounce |

See [easings.net](https://easings.net/) for visualizations of the standard easing curves.

## Troubleshooting

- **No custom colors:** check that custom colors are in the color event's `customData`. Put distribution arrays in `customData` on the color event or its box.
- **A pulse setting does nothing:** enable strobing with native `f` or a positive `strobeInterval`. `strobePulseWidth` does not start a strobe, and `strobeEasing` only affects `sf: 1`.
- **A fade changes the wrong interval:** put incoming `easing`, `colorEasing`, `strobeColorEasing`, and `easingType` on the destination event. Put pulse `strobeEasing` on the active event.
- **Preview differs from the game:** check that your ChroMapper build supports the authored extension. Excluded lights shown as black in distribution bands indicate selection, not an instruction to switch them off.
- **Lights wash out to white or bloom too much:** separate RGB from alpha/brightness using the [color and bloom guide](README-Colors.md) and its [visual recipes](README-Colors.md#color-goal-cheat-sheet).
