# Local-only Russian speech renderer. Text arrives via UTF-8 stdin, WAV via stdout.
import io
import json
import os
import pathlib
import sys
import wave
from piper_tts import PiperVoice, PiperConfig
import onnxruntime


def main():
    if len(sys.argv) != 2:
        raise ValueError("Model argument required")
    text = sys.stdin.buffer.read(40001).decode("utf-8", errors="strict").strip()
    if not text or len(text) > 10000:
        raise ValueError("Invalid speech input")
    model = pathlib.Path(sys.argv[1]).resolve(strict=True)
    options = onnxruntime.SessionOptions()
    options.intra_op_num_threads = min(4, max(1, (os.cpu_count() or 2) // 2))
    options.inter_op_num_threads = 1
    options.add_session_config_entry("session.intra_op.allow_spinning", "0")
    config = PiperConfig.from_dict(json.loads(pathlib.Path(str(model) + ".json").read_text(encoding="utf-8")))
    voice = PiperVoice(config=config, session=onnxruntime.InferenceSession(str(model), sess_options=options, providers=["CPUExecutionProvider"]))
    output = io.BytesIO()
    with wave.open(output, "wb") as wav:
        voice.synthesize_wav(text, wav)
    result=output.getvalue()
    if len(result) > 48 * 1024 * 1024:
        raise ValueError("Speech too long")
    sys.stdout.buffer.write(result)
    sys.stdout.buffer.flush()


if __name__ == "__main__":
    main()
