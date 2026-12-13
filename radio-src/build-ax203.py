"""Compile the two local Intel binaries, without opening a device or installing anything.
Requires python3, LLVM-MinGW x64 UCRT clang++, PATH set for this shell only.
"""
import pathlib, concurrent.futures, subprocess, os, sys
P=pathlib.Path
os.chdir(P(__file__).resolve().parent)
out=P('build/ax203')
out.mkdir(parents=True,exist_ok=True)
flags=['clang++','-std=c++20','-O2','-fms-extensions','-Wno-address-of-packed-member','-Wno-pragma-pack','-Wno-macro-redefined','-Wno-ignored-attributes','-Wno-deprecated-declarations','-DUNICODE','-D_UNICODE','-DWIN32_LEAN_AND_MEAN','-DNOMINMAX','-D_CRT_SECURE_NO_WARNINGS','-Iradiocommon/include','-Idriver/regproxy']
common=['radiocommon/src/'+k+'.cpp' for k in 'proxy dma plat_win ccmp rx_reorder wifi_sta tap crypto wpa3'.split()]+['iwxradio/src/fw.cpp']
radio=['iwxradio/src/'+k+'.cpp' for k in 'radio_main iwx iwx_sta iwx_scan'.split()]
tests=['iwxradio/tests/selftest.cpp']
def obj(src):return str(out/(P(src).stem+'.o'))
def compile(src):
    cmd=flags+['-c',src,'-o',obj(src)]
    r=subprocess.run(cmd,capture_output=True)
    (out/(P(src).stem+'.log')).write_bytes(r.stderr)
    if r.returncode: print(src, r.stderr.decode(errors="replace")[:900],flush=True)
    return r.returncode==0
with concurrent.futures.ThreadPoolExecutor(5) as pool:
    status=list(pool.map(compile,common+radio+tests))
if not all(status):sys.exit(1)
for name,src in [('iwx_selftest',tests),('nekodrop-radio',radio)]:
    subprocess.run(['clang++','-static','-s','-o',str(out/(name+'.exe'))]+list(map(obj,common+src))+['-lsetupapi','-lcfgmgr32','-lbcrypt','-lwinmm','-ladvapi32'],check=True)
