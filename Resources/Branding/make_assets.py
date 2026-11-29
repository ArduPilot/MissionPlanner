"""Builds every HCDI GCS brand asset from the one supplied artwork (hcdi-mark.png, white mark on
transparent). Run from the repo root:  python Resources/Branding/make_assets.py
Needs Pillow and the Inter font (set INTER_DIR if it is not in a standard place)."""
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
NAVY = (20, 33, 61, 255)
GOLD = (201, 162, 39, 255)
WHITE = (255, 255, 255, 255)
NAME = 'HCDI GCS'
SUB = 'GROUND CONTROL STATION'

def font(weight, size):
    for d in [os.environ.get('INTER_DIR', ''), '/usr/share/fonts/opentype/inter', 'C:/Windows/Fonts']:
        p = os.path.join(d, 'Inter-%s.otf' % weight)
        if d and os.path.exists(p):
            return ImageFont.truetype(p, size)
    raise SystemExit('Inter font not found; set INTER_DIR')

mark = Image.open(os.path.join(os.path.dirname(__file__), 'hcdi-mark.png')).convert('RGBA')
mark = mark.crop(mark.getchannel('A').getbbox())

def mark_h(h, colour=WHITE):
    w = round(mark.width * h / mark.height)
    m = mark.resize((w, h), Image.LANCZOS)
    solid = Image.new('RGBA', m.size, colour)
    solid.putalpha(m.getchannel('A'))
    return solid

def tile(size):
    """Navy rounded square with the whole mark inset: the app and window icon."""
    s = 4  # supersample for clean corners
    big = Image.new('RGBA', (size * s, size * s), (0, 0, 0, 0))
    ImageDraw.Draw(big).rounded_rectangle([0, 0, size * s - 1, size * s - 1], radius=round(size * s * .14), fill=NAVY)
    pad = round(size * s * .12)
    m = mark_h(size * s - 2 * pad)
    big.alpha_composite(m, ((size * s - m.width) // 2, pad))
    return big.resize((size, size), Image.LANCZOS)

def out(rel):
    p = os.path.join(ROOT, rel)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    return p

# App icon (exe, taskbar, window, splash title bar)
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
tile(256).save(out('mpdesktop.ico'), sizes=[(s, s) for s in sizes])
# Windows package tiles (appxmanifest.xml)
tile(150).save(out('mpdesktop150.png'))
tile(44).save(out('mpdesktop44.png'))

# Splash 600x375 (the form shows it centred in a 584x336 client area: about 8 px cut left/right, 19 px top/bottom)
sp = Image.new('RGBA', (600, 375), NAVY)
d = ImageDraw.Draw(sp)
m = mark_h(250)
sp.alpha_composite(m, (52, 62))
right = 566
f1, f2 = font('Bold', 52), font('SemiBold', 12)
tw = d.textlength(NAME, font=f1)
d.text((right - tw, 42), NAME, font=f1, fill=WHITE)
d.rectangle([right - tw, 104, right, 106], fill=GOLD)
sw = d.textlength(SUB, font=f2)
d.text((right - sw, 112 - 2), SUB, font=f2, fill=GOLD)   # version label sits below (y 126-151), credit at 151-164
d.rectangle([8, 352, 592, 355], fill=GOLD)
sp.convert('RGB').save(out('Resources/splashdark.jpg'), quality=94)
sp.convert('RGB').save(out('Resources/splash.jpg'), quality=94)

# Wordmarks 72 px high: light backgrounds (navy) and dark backgrounds (white)
def wordmark(w, colour):
    im = Image.new('RGBA', (w, 72), (0, 0, 0, 0))
    m = mark_h(60, colour)
    im.alpha_composite(m, (4, 6))
    f = font('Bold', 34)
    ImageDraw.Draw(im).text((4 + m.width + 14, 14), NAME, font=f, fill=colour)
    return im
wordmark(345, NAVY).save(out('Resources/missionplannerlogo.png'))
wordmark(288, WHITE).save(out('Resources/missionplannerlogodark.png'))
wordmark(345, NAVY).save(out('ExtLibs/Xamarin/Xamarin/Resources/missionplannerlogo.png'))  # Android/Mac build copy

# Web UI: white mark for the top bar, tile for the favicon
mark_h(56).save(out('OpsGCS/Web/img/mark.png'))
tile(64).save(out('OpsGCS/Web/img/favicon.png'))
print('brand assets written')
