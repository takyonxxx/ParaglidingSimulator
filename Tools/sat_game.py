# Arazi için uydu / hava fotoğrafı dokusunu üretir: Assets/Resources/Paraglider/OludenizSat.bytes
#
# Girdi: standart "XYZ" web karoları (Web Mercator, 256 x 256 piksel, y kuzeyden güneye artar), tek bir
# klasörde t_{x}_{y}.jpg ya da t_{x}_{y}.png adıyla. Karolar kullanım koşulları buna izin veren bir kaynaktan
# alınmalıdır (bu betik indirme yapmaz); dokuyu depoya koymadan önce kaynağın yeniden dağıtım koşuluna bak.
#
# Kullanım:
#   python -I Tools/sat_game.py --list <zoom>
#       Haritayı (12 x 12 km, merkez 36.540 K, 29.150 D) kaplayan karo aralığını ve piksel boyutunu yazdırır.
#   python -I Tools/sat_game.py <karo klasörü> <zoom> Assets/Resources/Paraglider/OludenizSat.bytes [boyut]
#       Karoları birleştirir, haritanın metre ızgarasına yeniden örnekler (yükseklik haritasıyla aynı
#       izdüşüm: Tools/dem_game.py) ve JPEG verisini .bytes uzantısıyla yazar. boyut: 2048 / 4096 / 8192
#       (varsayılan 4096; 8192 ekran kartında ~250 MB tutar).
#
# Oyun dosyayı açılışta okur (SimEnvironment.LoadSatellite); dosya yoksa kodla üretilen doku kullanılır.
# Zoom 16 ~1.9 m/piksel (650 karo), zoom 17 ~1.0 m/piksel (2500 karo).
import sys, math, os
import numpy as np
from PIL import Image

LAT0, LON0, SIZE = 36.540, 29.150, 12000.0
MLAT = 111132.0
MLON = 111320.0 * math.cos(math.radians(LAT0))

def lon2x(lon, n): return (lon + 180.0) / 360.0 * n
def lat2y(lat, n):
    r = math.radians(lat)
    return (1.0 - math.asinh(math.tan(r)) / math.pi) / 2.0 * n

def tile_range(zoom):
    n = 2 ** zoom
    half = SIZE / 2
    x0 = int(math.floor(lon2x(LON0 - half / MLON, n))); x1 = int(math.floor(lon2x(LON0 + half / MLON, n)))
    y0 = int(math.floor(lat2y(LAT0 + half / MLAT, n))); y1 = int(math.floor(lat2y(LAT0 - half / MLAT, n)))
    return x0, x1, y0, y1

def main():
    if len(sys.argv) >= 3 and sys.argv[1] == '--list':
        zoom = int(sys.argv[2])
        x0, x1, y0, y1 = tile_range(zoom)
        mpp = 40075016.686 * math.cos(math.radians(LAT0)) / (256 * 2 ** zoom)
        print('zoom %d: x = %d..%d, y = %d..%d  (%d karo)' % (zoom, x0, x1, y0, y1, (x1 - x0 + 1) * (y1 - y0 + 1)))
        print('cozunurluk ~%.2f m/piksel; harita ~%d piksel' % (mpp, round(SIZE / mpp)))
        print('dosya adi: t_{x}_{y}.jpg (ya da .png)')
        return
    if len(sys.argv) < 4:
        print(__doc__ or 'kullanim: sat_game.py <karo klasoru> <zoom> <cikti> [boyut]'); sys.exit(2)
    src, zoom, out = sys.argv[1], int(sys.argv[2]), sys.argv[3]
    size = int(sys.argv[4]) if len(sys.argv) > 4 else 4096
    n = 2 ** zoom
    x0, x1, y0, y1 = tile_range(zoom)
    W, H = (x1 - x0 + 1) * 256, (y1 - y0 + 1) * 256
    mos = np.zeros((H, W, 3), dtype=np.uint8)
    missing = []
    for x in range(x0, x1 + 1):
        for y in range(y0, y1 + 1):
            path = None
            for ext in ('jpg', 'jpeg', 'png'):
                p = os.path.join(src, 't_%d_%d.%s' % (x, y, ext))
                if os.path.exists(p): path = p; break
            if path is None: missing.append((x, y)); continue
            im = Image.open(path).convert('RGB')
            if im.size != (256, 256): im = im.resize((256, 256), Image.LANCZOS)
            mos[(y - y0) * 256:(y - y0 + 1) * 256, (x - x0) * 256:(x - x0 + 1) * 256] = np.asarray(im)
    if missing:
        print('EKSIK %d karo, ilkleri: %s' % (len(missing), missing[:8])); sys.exit(1)

    # Çıktı pikseli (i, j): i doğuya, j GÖRÜNTÜDE yukarıdan aşağı (kuzeyden güneye). Piksel merkezleri.
    px = SIZE / size
    xs = -SIZE / 2 + (np.arange(size) + 0.5) * px                 # yerel x (doğu)
    zs = SIZE / 2 - (np.arange(size) + 0.5) * px                  # yerel z (kuzey), ilk satır en kuzey
    fx = (lon2x(LON0 + xs / MLON, n) - x0) * 256 - 0.5
    fy = np.array([(lat2y(LAT0 + z / MLAT, n) - y0) * 256 - 0.5 for z in zs])
    ix = np.clip(np.floor(fx).astype(np.int64), 0, W - 2); tx = np.clip(fx - ix, 0, 1).astype(np.float32)
    iy = np.clip(np.floor(fy).astype(np.int64), 0, H - 2); ty = np.clip(fy - iy, 0, 1).astype(np.float32)
    res = np.zeros((size, size, 3), dtype=np.uint8)
    step = 256                                                    # bellek için satır öbekleri
    for r0 in range(0, size, step):
        r1 = min(size, r0 + step)
        ya, yt = iy[r0:r1], ty[r0:r1][:, None, None]
        a = mos[np.ix_(ya, ix)].astype(np.float32); b = mos[np.ix_(ya, ix + 1)].astype(np.float32)
        c = mos[np.ix_(ya + 1, ix)].astype(np.float32); d = mos[np.ix_(ya + 1, ix + 1)].astype(np.float32)
        t = tx[None, :, None]
        top = a + (b - a) * t; bot = c + (d - c) * t
        res[r0:r1] = np.clip(np.round(top + (bot - top) * yt), 0, 255).astype(np.uint8)
    tmp = out + '.jpg'
    Image.fromarray(res, 'RGB').save(tmp, 'JPEG', quality=90, subsampling=1)
    os.replace(tmp, out)
    print('yazildi %s  %d x %d  %.1f MB  (%.2f m/piksel)' % (out, size, size, os.path.getsize(out) / 1e6, px))

main()
