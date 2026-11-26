# Ölüdeniz yükseklik haritasını üretir: Assets/Resources/Paraglider/OludenizDem.bytes
#
# Kullanım:
#   1) Karoları boş bir klasöre indir (AWS Open Data "Terrain Tiles", terrarium PNG, zoom 12):
#        https://s3.amazonaws.com/elevation-tiles-prod/terrarium/12/{x}/{y}.png
#      x = 2378..2380, y = 1600..1602; dosya adı t_{x}_{y}.png
#   2) python -I Tools/dem_game.py <karo klasörü> Assets/Resources/Paraglider/OludenizDem.bytes
#
# Çıktı: 401 x 401 örnek, 16 bit küçük uçlu, değer = (yükseklik + 50 m) x 20. Harita 12 x 12 km,
# merkez 36.540 K, 29.150 D. Deniz (veride 0 m) kıyıdan uzaklaştıkça derinleşen bir diple değiştirilir.
# Betik ayrıca zirveyi, 1700 m pistini, başlangıç noktasını ve yerleşim yüksekliklerini yazdırır.
import sys, math, os
import numpy as np
from PIL import Image

src, out = sys.argv[1], sys.argv[2]
Z = 12
X0, X1, Y0, Y1 = 2378, 2380, 1600, 1602
N = 2 ** Z
LAT0, LON0, SIZE, GRID = 36.540, 29.150, 12000.0, 400

def lon2x(lon): return (lon + 180.0) / 360.0 * N
def lat2y(lat):
    r = math.radians(lat)
    return (1.0 - math.asinh(math.tan(r)) / math.pi) / 2.0 * N

W = (X1 - X0 + 1) * 256
H = (Y1 - Y0 + 1) * 256
dem = np.zeros((H, W), dtype=np.float32)
for x in range(X0, X1 + 1):
    for y in range(Y0, Y1 + 1):
        im = np.asarray(Image.open(os.path.join(src, 't_%d_%d.png' % (x, y))).convert('RGB'), dtype=np.float32)
        dem[(y - Y0) * 256:(y - Y0 + 1) * 256, (x - X0) * 256:(x - X0 + 1) * 256] = im[:, :, 0] * 256.0 + im[:, :, 1] + im[:, :, 2] / 256.0 - 32768.0

mlat = 111132.0
mlon = 111320.0 * math.cos(math.radians(LAT0))
n = GRID + 1
step = SIZE / GRID
zs = -SIZE / 2 + step * np.arange(n)
xs = -SIZE / 2 + step * np.arange(n)
lat = LAT0 + zs / mlat
lon = LON0 + xs / mlon
fy = np.array([(lat2y(a) - Y0) * 256 - 0.5 for a in lat])
fx = (lon2x(lon) - X0) * 256 - 0.5
iy = np.clip(np.floor(fy).astype(int), 0, H - 2); ty = np.clip(fy - iy, 0, 1)
ix = np.clip(np.floor(fx).astype(int), 0, W - 2); tx = np.clip(fx - ix, 0, 1)
a = dem[np.ix_(iy, ix)] * (1 - tx)[None, :] + dem[np.ix_(iy, ix + 1)] * tx[None, :]
b = dem[np.ix_(iy + 1, ix)] * (1 - tx)[None, :] + dem[np.ix_(iy + 1, ix + 1)] * tx[None, :]
hm = a * (1 - ty)[:, None] + b * ty[:, None]          # hm[j, i]: j kuzeye, i doğuya

# Deniz: veride deniz 0 m düz. Kıyıdan uzaklaştıkça derinleşen bir dip verilir (sığ kıyı, derin açık).
sea = hm < 0.6
dist = np.where(sea, 1e9, 0.0).astype(np.float32)
for it in range(140):
    d = dist.copy()
    d[1:, :] = np.minimum(d[1:, :], dist[:-1, :] + 1); d[:-1, :] = np.minimum(d[:-1, :], dist[1:, :] + 1)
    d[:, 1:] = np.minimum(d[:, 1:], dist[:, :-1] + 1); d[:, :-1] = np.minimum(d[:, :-1], dist[:, 1:] + 1)
    d[1:, 1:] = np.minimum(d[1:, 1:], dist[:-1, :-1] + 1.414); d[:-1, :-1] = np.minimum(d[:-1, :-1], dist[1:, 1:] + 1.414)
    d[1:, :-1] = np.minimum(d[1:, :-1], dist[:-1, 1:] + 1.414); d[:-1, 1:] = np.minimum(d[:-1, 1:], dist[1:, :-1] + 1.414)
    dist = d
dm = np.minimum(dist, 200.0) * step                    # kıyıya uzaklık (m)
depth = np.minimum(45.0, 0.6 + 0.035 * dm + 0.00006 * dm * dm)
hm = np.where(sea, -depth, np.maximum(hm, 0.8)).astype(np.float32)
print('harita', hm.shape, 'en dusuk %.1f en yuksek %.1f deniz orani %.2f' % (hm.min(), hm.max(), float(sea.mean())))

q = np.clip(np.round((hm + 50.0) * 20.0), 0, 65535).astype('<u2')
with open(out, 'wb') as f:
    f.write(q.tobytes())
print('yazildi', os.path.getsize(out), 'bayt')

def loc(j, i): return (xs[i], zs[j])
def at(x, z):
    i = int(round((x + SIZE / 2) / step)); j = int(round((z + SIZE / 2) / step))
    return float(hm[min(max(j, 0), GRID), min(max(i, 0), GRID)])

gy, gx = np.gradient(hm, step)
slope = np.hypot(gx, gy)
j0, i0 = np.unravel_index(np.argmax(hm), hm.shape)
print('zirve yerel x,z = %.0f, %.0f  %.0f m' % (xs[i0], zs[j0], hm[j0, i0]))

# 1700 m kalkışı: zirvenin batısında / kuzeybatısında, 1690-1710 m, eğimi az (pist), batıya-denize bakan yer.
best = None
for j in range(2, GRID - 1):
    for i in range(2, GRID - 1):
        h = hm[j, i]
        if h < 1690 or h > 1712: continue
        dx, dz = xs[i] - xs[i0], zs[j] - zs[j0]
        if dx > 100 or math.hypot(dx, dz) > 1600: continue
        s = float(slope[j - 1:j + 2, i - 1:i + 2].mean())
        west = float(gx[j, i])                          # + ise arazi doğuya yükseliyor = batıya bakan yamaç
        score = s - 0.25 * max(0.0, west) + 0.0002 * math.hypot(dx, dz)
        if best is None or score < best[0]: best = (score, j, i, s, west)
_, jt, it_, st, wt = best
print('kalkis 1700: yerel x,z = %.0f, %.0f  %.0f m  egim %.2f  bati %.2f' % (xs[it_], zs[jt], hm[jt, it_], st, wt))
# Başlangıç: kalkıştan yokuş aşağı 350 m açıkta.
d = np.array([-gx[jt, it_], -gy[jt, it_]]); d = d / (np.linalg.norm(d) + 1e-6)
for dd in (250, 350, 450):
    sx, sz = xs[it_] + d[0] * dd, zs[jt] + d[1] * dd
    print('  %d m asagi: x,z = %.0f, %.0f zemin %.0f m  yon (kuzeyden saat yonunde) %.0f derece' % (dd, sx, sz, at(sx, sz), math.degrees(math.atan2(d[0], d[1])) % 360))

# Yerleşimler: bilinen yaklaşık koordinatlar -> yerel; yükseklik ve eğim kontrolü.
for name, la, lo in [('Oludeniz', 36.5520, 29.1280), ('Hisaronu', 36.5730, 29.1330), ('Ovacik', 36.5810, 29.1520), ('Kidrak', 36.5290, 29.1300)]:
    x, z = (lo - LON0) * mlon, (la - LAT0) * mlat
    print('%-9s x,z = %6.0f, %6.0f  %6.1f m' % (name, x, z, at(x, z)))
# Ölüdeniz ovası: 3-30 m arası düz hücrelerin ağırlık merkezi (lagünün doğusu)
flat = (hm > 3) & (hm < 30) & (slope < 0.06)
jj, ii = np.nonzero(flat)
print('alcak duzluk hucre sayisi', len(jj))
if len(jj):
    # en büyük küme yaklaşık: medyan
    print('  medyan x,z = %.0f, %.0f' % (np.median(xs[ii]), np.median(zs[jj])))
    for qx in (10, 50, 90):
        print('  yuzdelik %d: x %.0f z %.0f' % (qx, np.percentile(xs[ii], qx), np.percentile(zs[jj], qx)))
# kaba önizleme
k = GRID // 60
chars = ' .:-=+*#%@'
for j in range(GRID, -1, -k * 2):
    print(''.join('~' if hm[j, i] < 0 else chars[min(9, int(hm[j, i] / 200.0))] for i in range(0, n, k)))
