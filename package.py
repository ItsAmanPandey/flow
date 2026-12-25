"""Build a Light-only Windows x64 tree with a private Python runtime."""
from pathlib import Path
from zipfile import ZipFile
import hashlib,os,subprocess,shutil,sys,tempfile
here=Path(__file__).resolve().parent
base=here/'build'
cache=Path(os.environ.get('FLOW_DOWNLOADS',str(base/'downloads'))).resolve()
cache.mkdir(exist_ok=True,parents=True)
base.mkdir(exist_ok=True)
stage=base/'stage'
if stage.exists():
    if stage.resolve().parent!=base.resolve() or stage.is_symlink():raise ValueError('Unsafe stage path')
    shutil.rmtree(stage)
stage.mkdir()
runtime=stage/'runtime'
def asset(name,url,sha):
    p=cache/name
    if not p.exists():
        tmp=p.with_suffix('.incomplete')
        subprocess.run(['curl.exe','-fsSL','--retry','3','-o',tmp,url],check=True)
        tmp.replace(p)
    h=hashlib.sha256()
    with p.open('rb') as f:
        for block in iter(lambda:f.read(1048576),b''):h.update(block)
    if h.hexdigest()!=sha:raise ValueError(f'Wrong SHA-256 for {p}')
    return p
def unzip(file,dest,keep=lambda n:True):
    with ZipFile(file) as z:
        for n in z.namelist():
            if keep(n):z.extract(n,dest)
py=asset('python-3.13.15-embed-amd64.zip','https://www.python.org/ftp/python/3.13.15/python-3.13.15-embed-amd64.zip','d1f04d990aee1253d8569e8e5104e30fa9f5fa830899f14843448872d936a2cf')
unzip(py,runtime)
(runtime/'python313._pth').write_text("python313.zip\n.\nLib/site-packages\n")
lib=runtime/'Lib/site-packages'
unzip(asset('numpy.whl','https://files.pythonhosted.org/packages/45/74/bb9161943fb65caf24e4bb04c788f5c7815e6cb78ac595e7f46781033c82/numpy-2.5.5-cp313-cp313-win_amd64.whl','e0608d1585557b68dcb6a70a41654f7536567960afad79d91752d2863b242b68'),lib,lambda n:'/tests/' not in n)
unzip(asset('original.whl','https://files.pythonhosted.org/packages/c6/85/7f8801d1f60d4e760dbe67bb0ae7c077a975f6c00fafceebb04eb73f4305/fermion_research-0.3.34-cp313-cp313-win_amd64.whl','8faed251b6a2ead25d38b3a222ab0954b2610fe3738bb23e7451f231f5c2649e'),lib,
    lambda n: (n.startswith('fermion_research-') or n.startswith('fermion/') and (n.count('/')==1 or n.startswith('fermion/_speech/'))) and not any(s in n for s in ('_phonon_nano','_engine_cpu/','.dylib','.so','_native_mlx/')))
unzip(asset('zstd.whl','https://files.pythonhosted.org/packages/54/b8/28fe13779bc242a9b34a3014eb46c4d5ff475ca2c68dcf9e1959f4b60693/zstandard-0.26.0-cp313-cp313-win_amd64.whl','48e60b83d172f2f47223d906937d8a82e59c03cee79edea749e2cd90cb679f9d'),lib)
phonon=asset('phonon-2.5.fsq','https://huggingface.co/FermionResearch/Phonon-2.5/resolve/main/phonon-2.5.fsq','49da2dbe8301433caf7486368afa98c8d1a0e0477fbbc465895713ff6b510a66')
subprocess.run([runtime/'python.exe','-B',here/'patch_engine.py'],cwd=stage,check=True)
subprocess.run([runtime/'python.exe','-B','-c',"from pathlib import Path;import sys;from fermion._speech.fetch import _unpack_fsq;_unpack_fsq(Path(sys.argv[1]), Path('weights'))",phonon],cwd=stage,check=True)
cleanup=stage/'cleanup'
unzip(asset('llama.zip','https://github.com/ggml-org/llama.cpp/releases/download/b13710/llama-b13710-bin-win-cpu-x64.zip','bcb60afc6f5d6ef4bb534fc150429d91862a2d1596aa6a7994a03464664593b8'),cleanup,
    lambda n:n.startswith(('ggml','llama-completion','LICENSE-')) and n!='ggml-rpc-server.exe' or n in ('llama-common.dll','llama.dll','mtmd.dll','libomp.dll'))
# App-local Microsoft runtime libraries already included in Python and NumPy.
for dll in ('vcruntime140.dll','vcruntime140_1.dll'):
    shutil.copyfile(runtime/dll,cleanup/dll)
shutil.copyfile(next((lib/'numpy.libs').glob('msvcp140-*.dll')),cleanup/'msvcp140.dll')
edit=asset('edit.gguf','https://huggingface.co/OpenWhispr/openwhispr-text-edit-0.8b-GGUF/resolve/main/openwhispr-text-edit-0.8b-v1-Q4_K_M.gguf','ff8c0e370a6be9cc4e0cc7937fe2cc14a3257a657d73e72c688e6de5248733a2')
shutil.copyfile(edit,cleanup/'edit.gguf')
shutil.copyfile(here/'flow-qwen.jinja',cleanup/'flow-qwen.jinja')
for file in ('Flow.exe','worker.py','LICENSE.txt','README.md'):
    shutil.copyfile(here/file,stage/file)
shutil.copytree(here/'notices',stage/'notices')
assert not (cleanup/'qwen.gguf').exists()
assert not (stage/'flow-settings.txt').exists()
subprocess.run([runtime/'python.exe','-I','-B','worker.py'],cwd=stage,input=b'',check=True)
print('Portable runtime verified')
# The uninstall list is explicit. User imports and other files are never recursively deleted.
with (base/'remove.nsh').open('w') as f:
    for entry in sorted(stage.rglob('*'),key=lambda p:-len(p.parts)):
        op='RMDir' if entry.is_dir() else 'Delete'
        f.write(f'{op} "$INSTDIR\\{entry.relative_to(stage)}"\n')
unzip(asset('nsis-3.11.zip','https://downloads.sourceforge.net/project/nsis/NSIS%203/3.11/nsis-3.11.zip','c7d27f780ddb6cffb4730138cd1591e841f4b7edb155856901cdf5f214394fa1'),base/'tool')
if (here/'setup.nsi').exists():subprocess.run([base/'tool/nsis-3.11/makensis.exe','/V2',here/'setup.nsi'],cwd=here,check=True)
