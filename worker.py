"""One-shot Phonon 2.5 worker. Input is mono signed 16 kHz PCM."""
import os, sys, json, ctypes
from pathlib import Path
from types import SimpleNamespace
os.environ.update(OPENBLAS_NUM_THREADS="1", OMP_NUM_THREADS="1", PHONON2_CPU_ONEDOT="1")
ctypes.windll.kernel32.SetPriorityClass(ctypes.windll.kernel32.GetCurrentProcess(), 0x4000)
import numpy as np
from fermion._speech import engine_phonon2_cpu as e, _engine_phonon2_cpu as native

def transcribe(data=None):
    root = Path(__file__).parent / "weights"
    lib = native.load_library()
    lib.phonon2_cpu_set_threads(2)
    sd, raw, packed, _ = e._read_container(root/e.CONTAINER, packed_lib=lib, wire=True, as_numpy=True)
    config = e.HF_CONFIG
    enc = native.CEncoder.from_tensors(lib, sd, packed, config["encoder_config"])
    cfg = SimpleNamespace(**config)
    biases = {k:v for k,v in sd.items() if "bias" in k and k.startswith(("decoder.", "joint."))}
    dec = native.CTdtDecoder(SimpleNamespace(config=cfg), raw, biases, cfg.vocab_size, 2)
    w,b = sd["encoder_projector.weight"],sd["encoder_projector.bias"]
    sd.clear()
    raw.clear()
    # Load weights while the tray app records, then block until release.
    if data is None:
        data = sys.stdin.buffer.read()
    x = np.frombuffer(data, dtype="<i2").astype("f") / 32768
    if x.size < 3000 or np.max(np.abs(x)) < .002:
        return ""
    x[1:] -= e.PREEMPH*x[:-1]
    n = e.N_FFT
    frames = np.lib.stride_tricks.sliding_window_view(np.pad(x,n//2), n)[::e.HOP]
    window = np.pad(np.hanning(e.WIN).astype("f"), (n-e.WIN)//2)
    power = abs(np.fft.rfft(frames * window))**2
    mel = np.log(power @ e.mel_filters().T + e.LOG_GUARD)
    mel = (mel-mel.mean(0))/(mel.std(0,ddof=1)+1e-5)
    hidden = enc.forward(np.ascontiguousarray(mel,dtype="f"))
    ids = dec.decode(hidden @ w.T + b)
    meta = json.loads((root/"config.json").read_bytes())
    vocab = meta.get("vocabulary") or meta["joint"]["vocabulary"]
    return "".join(vocab[i] for i in ids if i<len(vocab) and not e._special(vocab[i])).replace("\u2581"," ").strip()

if __name__ == "__main__":
    sys.stdout.buffer.write(transcribe().encode("utf8"))
