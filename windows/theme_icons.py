"""Render GLASS's G vector at each Windows icon size. Requires Pillow."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageColor

dest = Path(__file__).resolve().parents[1] / 'ui' / 'icons'
dest.mkdir(exist_ok=True)
for theme, value in dict(Violet='#a458ff', Ocean='#439eff', Emerald='#27d999',
                         Rose='#ff58a6', Orange='#ff852b', Lagoon='#18d3da', Ruby='#ff475e').items():
    rgb = ImageColor.getrgb(value)
    frames = []
    for size in (16, 20, 24, 32, 40, 48, 64, 128, 256):
        scale = 8
        n = scale * size
        def px(x):
            return round(x*n/64)
        mask = Image.new('L', (n,n))
        d = ImageDraw.Draw(mask)
        d.arc((px(1),px(1),px(63),px(63)), 0, 330, 255, px(8))
        d.line([(px(33),px(32)), (px(59),px(32)), (px(59),px(52))],255,px(8))
        for x,y in [(55.38,18.5),(33,32),(59,32),(59,52)]:
            d.ellipse((px(x-4),px(y-4),px(x+4),px(y+4)),255)
        frame = Image.new('RGB',(size,size))
        pen = ImageDraw.Draw(frame)
        for k in range(2*size):
            t = k/(2*size)
            color = tuple(round(v+(255-v)*max(0, .94-1.65*t)-v*max(0,t-.65)*.75) for v in rgb)
            pen.line((0,k,k,0),color)
        frame.putalpha(mask.resize(frame.size, Image.Resampling.LANCZOS))
        frames.append(frame)
    frames[-1].save(dest/(theme+'.ico'), bitmap_format='bmp',
                    sizes=[i.size for i in frames], append_images=frames[:-1])
