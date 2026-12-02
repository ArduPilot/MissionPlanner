"""Rebuilds android-tutorial-5-debug.aar against GStreamer 1.28.9.

Keeps from the old aar: AndroidManifest.xml, R.txt, res/, and the tutorial / FileDialog classes in
classes.jar (plain Java, independent of the GStreamer version). Replaces: the native libraries for
every ABI (libgstreamer_android.so, libtutorial-5.so, libc++_shared.so from ndk-build), the
org.freedesktop.gstreamer classes (GStreamer + androidmedia, compiled from the 1.28.9 sources that
gstreamer-1.0.mk generated) and the assets (fontconfig, SSL certificates).

python assemble_aar.py <old.aar> <tutorial5 build dir> <android.jar> <javac> <out.aar>
"""
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile

old_aar, build, android_jar, javac, out_aar = sys.argv[1:6]
work = tempfile.mkdtemp(prefix='aar-')

with zipfile.ZipFile(old_aar) as z:
    z.extractall(os.path.join(work, 'old'))
old = os.path.join(work, 'old')

# java: everything gstreamer-1.0.mk put under src/org/freedesktop/gstreamer
src = os.path.join(build, 'src')
java_files = [os.path.join(r, f) for r, _, fs in os.walk(src) for f in fs if f.endswith('.java')]
assert java_files, 'no java sources in ' + src
classes = os.path.join(work, 'classes')
os.makedirs(classes)
subprocess.check_call([javac, '-nowarn', '-source', '8', '-target', '8', '-bootclasspath', android_jar,
                       '-d', classes] + java_files)

# classes.jar: old non-gstreamer classes + new gstreamer classes
new_jar = os.path.join(work, 'classes.jar')
with zipfile.ZipFile(os.path.join(old, 'classes.jar')) as zin, \
        zipfile.ZipFile(new_jar, 'w', zipfile.ZIP_DEFLATED) as zout:
    kept = 0
    for item in zin.infolist():
        name = item.filename
        if name.startswith('org/freedesktop/gstreamer/') and not name.startswith('org/freedesktop/gstreamer/tutorials/'):
            continue
        # the old build put the fonts into classes.jar, where AssetManager does not see them
        if name.startswith('assets/'):
            continue
        zout.writestr(item, zin.read(name))
        kept += 1
    added = 0
    for r, _, fs in os.walk(classes):
        for f in fs:
            full = os.path.join(r, f)
            zout.write(full, os.path.relpath(full, classes).replace(os.sep, '/'))
            added += 1
print('classes.jar: kept', kept, 'added', added)

with zipfile.ZipFile(out_aar, 'w', zipfile.ZIP_DEFLATED) as z:
    for name in ('AndroidManifest.xml', 'R.txt'):
        z.write(os.path.join(old, name), name)
    for r, _, fs in os.walk(os.path.join(old, 'res')):
        for f in fs:
            full = os.path.join(r, f)
            z.write(full, os.path.relpath(full, old).replace(os.sep, '/'))
    z.write(new_jar, 'classes.jar')
    libs = os.path.join(build, 'libs')
    for abi in sorted(os.listdir(libs)):
        for f in sorted(os.listdir(os.path.join(libs, abi))):
            if f.endswith('.so'):
                z.write(os.path.join(libs, abi, f), 'jni/%s/%s' % (abi, f))
    assets = os.path.join(build, 'assets')
    for r, _, fs in os.walk(assets):
        for f in fs:
            full = os.path.join(r, f)
            z.write(full, 'assets/' + os.path.relpath(full, assets).replace(os.sep, '/'))

with zipfile.ZipFile(out_aar) as z:
    names = z.namelist()
print('aar:', out_aar, len(names), 'entries,', os.path.getsize(out_aar) // 1048576, 'MB')
for n in names:
    if n.startswith('jni/') or n.startswith('assets/') and n.count('/') < 3:
        print(' ', n)
shutil.rmtree(work, ignore_errors=True)
