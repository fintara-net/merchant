# Flat, logo-free product illustrations, 800x800, rendered later by headless Chrome
BG = '<rect width="800" height="800" fill="#f6f4fa"/><ellipse cx="400" cy="700" rx="250" ry="26" fill="#e4dfef"/>'
def svg(body): return f'<svg xmlns="http://www.w3.org/2000/svg" width="800" height="800" viewBox="0 0 800 800"><defs>{DEFS}</defs>{BG}{body}</svg>'
DEFS = '''
<linearGradient id="scrA" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#3b82c4"/><stop offset="1" stop-color="#7cc6d9"/></linearGradient>
<linearGradient id="scrB" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#4a3fb0"/><stop offset="1" stop-color="#c58adb"/></linearGradient>
<linearGradient id="scrC" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#1f6f5c"/><stop offset="1" stop-color="#e3b85a"/></linearGradient>
<linearGradient id="tv1" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#20366b"/><stop offset=".55" stop-color="#c96f4a"/><stop offset=".56" stop-color="#2d4a3e"/><stop offset="1" stop-color="#16281f"/></linearGradient>
<linearGradient id="tv2" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#0f4c75"/><stop offset="1" stop-color="#3fa7a0"/></linearGradient>
<linearGradient id="steel" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#cfd3da"/><stop offset=".5" stop-color="#eef0f3"/><stop offset="1" stop-color="#c3c8d0"/></linearGradient>
<linearGradient id="white" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ffffff"/><stop offset="1" stop-color="#e8e9ee"/></linearGradient>
<linearGradient id="box" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#d9b77e"/><stop offset="1" stop-color="#b98f52"/></linearGradient>
'''
def phone(body_col, scr, cams, rx=58):
    return svg(f'''
<g transform="translate(250 90)">
 <rect x="22" y="10" width="300" height="590" rx="{rx}" fill="#000" opacity=".12"/>
 <rect x="0" y="0" width="300" height="590" rx="{rx}" fill="{body_col}"/>
 <rect x="14" y="14" width="272" height="562" rx="{rx-12}" fill="url(#{scr})"/>
 <circle cx="150" cy="44" r="10" fill="#111"/>
 <rect x="104" y="548" width="92" height="7" rx="3.5" fill="#fff" opacity=".7"/>
 <rect x="304" y="150" width="6" height="80" rx="3" fill="{body_col}"/>
 {cams}
</g>''')
imgs = {
 'SM-A56': phone('#1c2333','scrA','<circle cx="70" cy="300" r="70" fill="#fff" opacity=".12"/><circle cx="210" cy="180" r="110" fill="#fff" opacity=".10"/>'),
 'IP-16': phone('#5b6fb5','scrB','<circle cx="150" cy="230" r="90" fill="#fff" opacity=".14"/><circle cx="150" cy="230" r="50" fill="#fff" opacity=".12"/>', rx=64),
 'RM-N14': phone('#3a2f5c','scrC','<path d="M14 420 Q150 330 286 420 L286 520 Q150 600 14 520Z" fill="#fff" opacity=".12"/>'),
 'LG-55UHD': svg('''
<rect x="95" y="190" width="610" height="370" rx="14" fill="#16181d"/>
<rect x="107" y="202" width="586" height="346" rx="6" fill="url(#tv1)"/>
<circle cx="520" cy="330" r="44" fill="#f3c46b" opacity=".9"/>
<path d="M107 430 L230 360 L330 420 L450 340 L693 450 L693 548 L107 548Z" fill="#20372d" opacity=".9"/>
<rect x="330" y="560" width="140" height="18" rx="4" fill="#2a2d34"/>
<rect x="250" y="578" width="300" height="20" rx="10" fill="#33363e"/>'''),
 'SM-43FHD': svg('''
<rect x="150" y="220" width="500" height="300" rx="12" fill="#1a1c22"/>
<rect x="161" y="231" width="478" height="278" rx="5" fill="url(#tv2)"/>
<circle cx="300" cy="330" r="60" fill="#fff" opacity=".12"/><circle cx="470" cy="400" r="90" fill="#fff" opacity=".08"/>
<path d="M210 520 L190 600 M590 520 L610 600" stroke="#2a2d34" stroke-width="14" stroke-linecap="round"/>'''),
 'WP-265': svg('''
<rect x="245" y="70" width="310" height="610" rx="22" fill="url(#steel)"/>
<rect x="245" y="70" width="310" height="610" rx="22" fill="none" stroke="#b7bcc5" stroke-width="3"/>
<line x1="245" y1="270" x2="555" y2="270" stroke="#a9aeb8" stroke-width="4"/>
<rect x="510" y="120" width="12" height="110" rx="6" fill="#9aa0aa"/>
<rect x="510" y="310" width="12" height="190" rx="6" fill="#9aa0aa"/>
<rect x="280" y="660" width="40" height="20" rx="4" fill="#8d929b"/><rect x="480" y="660" width="40" height="20" rx="4" fill="#8d929b"/>'''),
 'DK-15AC': svg('''
<rect x="110" y="250" width="580" height="190" rx="40" fill="url(#white)"/>
<rect x="110" y="250" width="580" height="190" rx="40" fill="none" stroke="#d4d6de" stroke-width="3"/>
<rect x="150" y="380" width="500" height="22" rx="11" fill="#d9dce3"/>
<circle cx="620" cy="300" r="8" fill="#5cc0a8"/>
<path d="M230 470 q30 40 0 80 M330 470 q30 40 0 80 M430 470 q30 40 0 80 M530 470 q30 40 0 80" fill="none" stroke="#8fc9e8" stroke-width="8" stroke-linecap="round" opacity=".8"/>'''),
 'LG-8WM': svg('''
<rect x="200" y="110" width="400" height="560" rx="26" fill="url(#white)"/>
<rect x="200" y="110" width="400" height="560" rx="26" fill="none" stroke="#d2d4dc" stroke-width="3"/>
<line x1="200" y1="200" x2="600" y2="200" stroke="#d2d4dc" stroke-width="3"/>
<rect x="230" y="140" width="110" height="34" rx="8" fill="#e2e4ea"/><circle cx="520" cy="157" r="22" fill="#c9ccd4"/>
<circle cx="400" cy="420" r="150" fill="#cfd3db"/><circle cx="400" cy="420" r="118" fill="#3d4a5c"/>
<circle cx="400" cy="420" r="118" fill="url(#tv2)" opacity=".55"/><path d="M300 450 q100 -60 200 0" stroke="#fff" stroke-width="10" fill="none" opacity=".35"/>'''),
}
def demo_box(badge):
    return svg(f'''
<path d="M200 300 L400 220 L600 300 L600 560 L400 640 L200 560Z" fill="url(#box)"/>
<path d="M200 300 L400 380 L600 300" fill="none" stroke="#9c7640" stroke-width="5"/>
<line x1="400" y1="380" x2="400" y2="640" stroke="#9c7640" stroke-width="5"/>
<path d="M300 260 L500 340 L500 410" fill="none" stroke="#efe0c2" stroke-width="22" opacity=".8"/>
<g transform="translate(560 220)">{badge}</g>''')
imgs['DEMO-FAILED'] = demo_box('<circle r="78" fill="#c2413b"/><path d="M-30 -30 L30 30 M30 -30 L-30 30" stroke="#fff" stroke-width="16" stroke-linecap="round"/>')
imgs['DEMO-PARTIAL'] = demo_box('<circle r="78" fill="#fff" stroke="#c9952e" stroke-width="10"/><path d="M0 -68 A68 68 0 0 1 0 68 Z" fill="#c9952e"/>')
for k,v in imgs.items(): open(f'{k}.svg','w').write(v)
print(len(imgs))
