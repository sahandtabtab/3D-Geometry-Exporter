"""Opt-in real Inkscape paste. Replaces the clipboard with the sample."""
import base64
import ctypes as ct
from ctypes import wintypes as wt
import os
from pathlib import Path
import subprocess as sp
import sys
import time
import uuid
from xml.etree import ElementTree as ET

if sys.argv[1:] != ["--replace-clipboard"]:
    sys.exit("Explicit --replace-clipboard is required for this test.")
root = Path(__file__).resolve().parents[1]
build = root / "build"
profile = root / ".work" / "inkscape"
ink = Path(os.environ["ProgramFiles"]) / "Inkscape/bin/inkscape.exe"
env = dict(os.environ)
for key in ("APPDATA","LOCALAPPDATA","XDG_CONFIG_HOME","XDG_CACHE_HOME","XDG_DATA_HOME","HOME","USERPROFILE","TEMP","TMP"):
    env[key] = str(profile)
env["INKSCAPE_PROFILE_DIR"] = str(profile/"profile")
env["FONTCONFIG_FILE"] = str(profile/"fonts.conf")
profile.mkdir(exist_ok=True, parents=True)
config = ET.Element("fontconfig")
ET.SubElement(config, "dir").text = (Path(os.environ["WINDIR"]) / "Fonts").as_posix()
ET.SubElement(config, "cachedir").text = (profile / "cache").as_posix()
ET.ElementTree(config).write(env["FONTCONFIG_FILE"], encoding="utf-8")
keys = profile / "profile/keys/default.xml"
keys.parent.mkdir(exist_ok=True, parents=True)
# Inkscape 1.4's CLI cannot dispatch win.paste. Set two single-key
# accelerators in the private test profile and only target our new window.
keys.write_text("""<keys name="Test">
<bind gaction="win.paste" keys="F7"/>
<bind gaction="win.document-save" keys="F8"/>
</keys>""")
tag = "Geometry" + uuid.uuid4().hex[:12]
doc = build / (tag + ".svg")
doc.write_text('<svg xmlns="http://www.w3.org/2000/svg" width="200mm" height="120mm" viewBox="0 0 200 120"/>')
api = ct.windll.user32
api.GetWindowThreadProcessId.argtypes = (wt.HWND, ct.POINTER(wt.DWORD))
api.PostMessageW.argtypes = (wt.HWND,wt.UINT,wt.WPARAM,wt.LPARAM)
api.GetWindowTextW.argtypes = (wt.HWND,wt.LPWSTR,ct.c_int)
def title(hwnd):
    buf = ct.create_unicode_buffer(1024)
    api.GetWindowTextW(hwnd, buf, len(buf))
    return buf.value

def owned(hwnd):
    pid = wt.DWORD()
    api.GetWindowThreadProcessId(hwnd,ct.byref(pid))
    return app.poll() is None and pid.value == app.pid and tag in title(hwnd)

windows = []
@ct.WINFUNCTYPE(wt.BOOL,wt.HWND,wt.LPARAM)
def find(hwnd, _):
    if owned(hwnd):
        windows.append(hwnd)
    return True

def press(hwnd, vk):
    if not owned(hwnd):
        raise RuntimeError("Expected test document")
    param = 1 | (api.MapVirtualKeyW(vk, 0) << 16)
    api.PostMessageW(hwnd,0x100,vk,param)
    time.sleep(.12)
    api.PostMessageW(hwnd,0x101,vk,param | (3<<30))

info = sp.STARTUPINFO()
info.dwFlags |= sp.STARTF_USESHOWWINDOW
info.wShowWindow = sp.SW_HIDE
app = sp.Popen([str(ink),"--app-id-tag="+tag,str(doc)],cwd=build,env=env,startupinfo=info)
try:
    for _ in range(180):
        api.EnumWindows(find,0)
        if windows: break
        time.sleep(.25)
    if not windows:
        raise RuntimeError("Inkscape test window did not open")
    hwnd = windows[-1]
    time.sleep(5)
    print("Test document",title(hwnd),flush=True)
    sp.run(["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",str(root/"tools/smoke.ps1"),
            "-ReplaceClipboard"],cwd=root,check=True)
    fmt = api.RegisterClipboardFormatW("image/x-inkscape-svg")
    if not api.IsClipboardFormatAvailable(fmt):
        raise RuntimeError("Missing SVG. Skipping paste.")
    for _ in range(3):
        press(hwnd,0x76)
        for _ in range(20):
            time.sleep(.25)
            if "*" in title(hwnd): break
        if "*" in title(hwnd): break
    print("After Paste",title(hwnd),flush=True)
    if "*" not in title(hwnd): raise RuntimeError("No edit observed in Inkscape")
    press(hwnd,0x77)
    for _ in range(40):
        time.sleep(.25)
        if "*" not in title(hwnd) and doc.stat().st_size > 100: break
finally:
    if windows and owned(windows[-1]):
        api.PostMessageW(windows[-1],0x10,0,0)
    try: app.wait(timeout=5)
    except sp.TimeoutExpired:
        app.terminate()
        app.wait()
result = ET.parse(doc)
ns = "{http://www.w3.org/2000/svg}"
group = next(g for g in result.iter(ns+"g") if "data-3d-geometry-exporter" in g.attrib)
scene = ET.fromstring(base64.b64decode(group.get("data-3d-geometry-exporter")))
assert len(scene.findall("item")) == 7 and float(scene.get("px")) == 350
assert len(list(group.iter(ns+"path"))) == 19, "Expected 19 paths"
assert len(list(group.iter(ns+"circle"))) == 9, "Expected 9 circles"
print("PASS   All 28 objects and scene metadata preserved inside one group", group.get("transform"),flush=True)

def measure(path):
    sizes = sp.check_output([str(ink.with_suffix(".com")), "--query-width", "--query-height", str(path)],
                            env=env,cwd=build,text=True,timeout=40)
    return list(map(float,sizes.splitlines()))

original, pasted = measure(root/"sphere_diagram.svg"), measure(doc)
print("Original bounds in px",original,"Pasted at half size",pasted,flush=True)
assert len(pasted) == len(original) == 2
for a,b in zip(original,pasted):
    assert abs(a/2-b) < .02, "Size changed on paste"
print("PASS   Physical dimensions in Inkscape")
