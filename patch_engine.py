from pathlib import Path
p=Path("runtime/Lib/site-packages/fermion/_speech/_engine_phonon2_cpu/__init__.py")
s=p.read_text(encoding="utf8")
assert "torch.arange(0, d, 2, dtype=torch.float)" in s
tmp=p.with_suffix(".tmp")
tmp.write_text(s.replace("        import torch\n","        # Flow modification: NumPy position frequencies\n").replace("torch.arange(0, d, 2, dtype=torch.float)","np.arange(0, d, 2, dtype=np.float32)"),encoding="utf8")
tmp.replace(p)
