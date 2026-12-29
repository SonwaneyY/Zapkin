// Writes the film to a video: asks the page for each frame and hands it to ffmpeg.
//   npm install puppeteer-core   (once, anywhere above this folder; needs Chrome and ffmpeg)
//   node design/film.mjs design/film.html docs/zapkin.mp4
//   node design/film.mjs design/film-desk.html docs/zapkin-screen.mp4
//   node design/film.mjs design/film-desk.html docs/zapkin-zoom.mp4 cut=zoom
import puppeteer from 'puppeteer-core';
import { spawn } from 'node:child_process';
import { pathToFileURL } from 'node:url';
const [page_, out, query = ''] = process.argv.slice(2);
const browser = await puppeteer.launch({ executablePath: 'C:/Program Files/Google/Chrome/Application/chrome.exe', headless: true, args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--force-device-scale-factor=1'] });
const page = await browser.newPage();
await page.setViewport({ width: 1920, height: 1080, deviceScaleFactor: 1 });
page.on('console', (m) => console.log('page:', m.text())); page.on('pageerror', (e) => console.log('page error:', e.message));
await page.goto(pathToFileURL(page_).href + '?render' + (query ? '&' + query : ''));
const { frames, FPS } = await page.evaluate(() => ({ frames: film.frames, FPS: film.FPS }));
const ffmpeg = spawn('ffmpeg', ['-y', '-loglevel', 'error', '-f', 'image2pipe', '-framerate', String(FPS), '-c:v', 'png', '-i', '-', '-c:v', 'libx264', '-preset', 'slow', '-crf', '14', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', out], { stdio: ['pipe', 'inherit', 'inherit'] });
for (let i = 0; i < frames; i++) {
  const data = await page.evaluate(() => film.frame());
  if (!ffmpeg.stdin.write(Buffer.from(data.slice(22), 'base64'))) await new Promise((r) => ffmpeg.stdin.once('drain', r));
}
ffmpeg.stdin.end(); await new Promise((r) => ffmpeg.on('close', r)); await browser.close();
console.log('frames written:', frames);
