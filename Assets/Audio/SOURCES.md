# Audio sources

## Ship voice lines (`Assets/Audio/Voice/`)

Generated offline with Piper TTS (`python -m piper`) from the texts in
`Tools/voice_lines.json` by the script `Tools/voice_lines.py`.

Command used (per line):
```
echo "Text." | ~/Develop/assets/tts/venv/bin/python -m piper \
  -m ~/Develop/assets/tts/voices/<voice>.onnx -f out.wav --length-scale <n>
```

### Voices

| Voice | Language | Piper model | Licence | Source | Used by |
|---|---|---|---|---|---|
| cori (high) | en_GB | `en_GB-cori-high` | Public domain (recordings from LibriVox) | https://librivox.org / https://brycebeattie.com/files/tts/ | Halden (1.0), Averline (1.1), Celandine (1.15), Tarnholt (1.05) |
| ljspeech (high) | en_US | `en_US-ljspeech-high` | Public domain (LJ Speech Dataset) | https://keithito.com/LJ-Speech-Dataset/ / https://brycebeattie.com/files/tts/ | Isenmark (0.95), Skerrow (0.85) |

The number in parentheses is the Piper `--length-scale` (higher = slower speech).

Model cards: `~/Develop/assets/tts/voices/en_GB-cori-high_MODEL_CARD` and
`~/Develop/assets/tts/voices/en_US-ljspeech-high_MODEL_CARD`.

No real person and no other game's ship was imitated. Ruddock Yard ships have no
voice lines (only the existing procedural beeps).

## Gun sounds (`Assets/Audio/Guns/`)

Synthesised WAV files (see project history). Not part of this change.
