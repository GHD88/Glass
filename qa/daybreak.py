"""Generate the eight original Glass daylight wallpapers for both shells."""
from pathlib import Path
root=Path(__file__).resolve().parents[1]
palettes={
 'Violet':('f6f1ff','c4b8ff','8953eb','f9c4ff','837cf6'),
 'Rose':('fff3f8','ffc2df','d34784','ffcab7','be75ef'),
 'Ocean':('f1f8ff','a9dbff','407cea','86f7f3','4567d9'),
 'Emerald':('f0fdf7','9fe5ca','13906e','b0f3db','71bed4'),
 'Orange':('fff8ef','ffcd94','f17220','ffe580','fa9679'),
 'Lagoon':('ebfbff','9be7f2','07889c','76ffcc','498dea'),
 'Ruby':('fff3f5','ffbdd0','da3655','ffbaa8','b447a5'),
 'Clay':('fff8ef','edceb2','aa6346','ffe5ae','cd8360')
}
def stops(*values):
 return ''.join(f'<stop offset="{p}%" stop-color="#{c}" stop-opacity="{a}"/>' for p,c,a in values)
for name,(milk,mist,deep,glint,cool) in palettes.items():
 svg=f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1600 1000" preserveAspectRatio="none">
<defs>
 <radialGradient id="sky" cx="48%" cy="44%" r="82%">{stops((0,'ffffff',1),(47,milk,1),(83,mist,1),(100,cool,.74))}</radialGradient>
 <linearGradient id="satin" x1="0" x2=".28" y1="0" y2="1">{stops((0,cool,.69),(46,mist,.33),(65,'ffffff',.9),(76,glint,.51),(94,deep,.43),(100,'ffffff',.98))}</linearGradient>
 <linearGradient id="edge" x1=".03" y1="0" x2=".68" y2=".8">{stops((0,mist,.22),(39,'ffffff',.93),(52,cool,.64),(55,'ffffff',.92),(91,glint,.15))}</linearGradient>
 <linearGradient id="silk" x1=".17" y1=".1" x2=".77" y2=".84">{stops((0,mist,0),(41,'ffffff',.48),(64,cool,.39),(74,deep,.31),(76,'ffffff',.87),(98,glint,.12))}</linearGradient>
 <g id="fold">
  <path d="M-50 -40H1120C632 77 351 18 257 275S72 454 -50 660Z" fill="url(#satin)"/>
  <path d="M-30 591 C265 241 74 226 547 117 Q837 51 912 -12 H725 Q102 19 -30 292" fill="url(#edge)"/>
  <path d="M-15 447C125 125 311 211 671 42 Q739 11 758 -10" fill="none" stroke="#fff" stroke-width="2.4" opacity=".92"/>
  <path d="M-23 373C210 211 172 149 574 86L883 -16H-23Z" fill="url(#silk)"/>
 </g>
</defs>
<path fill="url(#sky)" d="M0 0H1600V1000H0Z"/>
<use href="#fold" opacity=".83"/>
<use href="#fold" transform="translate(1600 1000) scale(-1.15 -0.83)"/>
<path d="M-40 1060Q800 1050 1138 795T1640 328V1030Z" fill="url(#silk)" opacity=".8"/>
<path d="M1575 -40Q1078 55 1457 278T1660 542V-40Z" fill="url(#edge)" opacity=".48"/>
</svg>'''
 for shell in ('ui','mobile'):
  (root/shell/'wall'/(name+'Day.svg')).write_text(svg,encoding='utf-8')

