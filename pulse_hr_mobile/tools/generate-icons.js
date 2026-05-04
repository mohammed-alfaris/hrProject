const sharp = require('sharp');
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..');
const SVG_PATH = path.join(ROOT, 'assets', 'logo.svg');
const ASSETS_DIR = path.join(ROOT, 'assets');

const svg = fs.readFileSync(SVG_PATH);

async function build() {
  // 1) Main launcher icon: 1024x1024 with white background, logo at 60% size centered.
  const innerSize = 614; // ~60% of 1024
  const innerLogo = await sharp(svg).resize(innerSize, innerSize, { fit: 'contain', background: { r: 0, g: 0, b: 0, alpha: 0 } }).png().toBuffer();
  await sharp({
    create: { width: 1024, height: 1024, channels: 4, background: { r: 255, g: 255, b: 255, alpha: 1 } }
  })
    .composite([{ input: innerLogo, gravity: 'center' }])
    .png()
    .toFile(path.join(ASSETS_DIR, 'icon.png'));
  console.log('wrote assets/icon.png (1024x1024 white bg)');

  // 2) Adaptive foreground: 1024x1024 transparent, logo at 50% (Android safe area is 66% of canvas).
  const fgInner = 512;
  const fgLogo = await sharp(svg).resize(fgInner, fgInner, { fit: 'contain', background: { r: 0, g: 0, b: 0, alpha: 0 } }).png().toBuffer();
  await sharp({
    create: { width: 1024, height: 1024, channels: 4, background: { r: 0, g: 0, b: 0, alpha: 0 } }
  })
    .composite([{ input: fgLogo, gravity: 'center' }])
    .png()
    .toFile(path.join(ASSETS_DIR, 'icon_foreground.png'));
  console.log('wrote assets/icon_foreground.png (1024x1024 transparent)');

  // 3) Splash image: 768x768 transparent, logo at native size.
  const splashLogo = await sharp(svg).resize(640, 640, { fit: 'contain', background: { r: 0, g: 0, b: 0, alpha: 0 } }).png().toBuffer();
  await sharp({
    create: { width: 768, height: 768, channels: 4, background: { r: 0, g: 0, b: 0, alpha: 0 } }
  })
    .composite([{ input: splashLogo, gravity: 'center' }])
    .png()
    .toFile(path.join(ASSETS_DIR, 'splash.png'));
  console.log('wrote assets/splash.png (768x768 transparent)');
}

build().catch((e) => { console.error(e); process.exit(1); });
