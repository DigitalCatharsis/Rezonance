// РЕЗОНАНС — чтение формата mp3 без декодера: обход заголовков MPEG-кадров.
// Декодера в контуре нет (ни ffmpeg, ni mp3-парсера), а длительность файла обязана быть фактом,
// а не догадкой по имени: в сэмпл-паке длина в имени — это нота, а не запись.
const fs = require('fs');

const BITRATE = {
  // index 1..14, layer III
  mpeg1: [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320],
  mpeg2: [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160],
};
const RATE = {
  3: [44100, 48000, 32000], // MPEG1
  2: [22050, 24000, 16000], // MPEG2
  0: [11025, 12000, 8000],  // MPEG2.5
};

function skipId3v2(buf, off) {
  if (off + 10 > buf.length) return off;
  if (buf.toString('latin1', off, off + 3) !== 'ID3') return off;
  if ((buf[off + 5] & 0xff) !== 0) return off + 10; // only unsynchronised-less tags are expected
  const size = ((buf[off + 6] & 0x7f) << 21) | ((buf[off + 7] & 0x7f) << 14) |
               ((buf[off + 8] & 0x7f) << 7) | (buf[off + 9] & 0x7f);
  return off + 10 + size;
}

function analyse(path) {
  const buf = fs.readFileSync(path);
  let off = skipId3v2(buf, 0);
  const out = { file: path.split(/[\\/]/).pop(), frames: 0, bytes: buf.length, error: null };
  let sr = 0, spf = 0, mode = '', brand = '', vbr = null, xingsize = 0;
  let scanned = 0;
  while (off + 4 <= buf.length) {
    if (buf[off] === 0xff && (buf[off + 1] & 0xe0) === 0xe0) {
      const versionId = (buf[off + 1] >> 3) & 3;   // 3=MPEG1, 2=MPEG2, 0=MPEG2.5
      const layerBits = (buf[off + 1] >> 1) & 3;   // 1 = Layer III
      if (versionId === 1 || layerBits !== 1) { off++; scanned++; continue; }
      const brIdx = (buf[off + 2] >> 4) & 15;
      const srIdx = (buf[off + 2] >> 2) & 3;
      const pad = (buf[off + 2] >> 1) & 1;
      const chan = (buf[off + 3] >> 6) & 3;        // 3=mono, else stereo/joint
      if (srIdx === 3 || brIdx === 0 || brIdx === 15) { off++; scanned++; continue; }
      const mpeg1 = versionId === 3;
      const bitrate = (mpeg1 ? BITRATE.mpeg1 : BITRATE.mpeg2)[brIdx];
      const sampleRate = RATE[versionId][srIdx];
      const samplesPerFrame = mpeg1 ? 1152 : 576;
      const frameLen = Math.floor(samplesPerFrame / 8 * bitrate * 1000 / sampleRate) + pad;
      if (frameLen < 24) { off++; scanned++; continue; }
      if (out.frames === 0) {
        sr = sampleRate; spf = samplesPerFrame;
        mode = chan === 3 ? 'mono' : (chan === 2 ? 'dual' : 'stereo/joint');
        brand = (mpeg1 ? 'MPEG1' : versionId === 2 ? 'MPEG2' : 'MPEG2.5') + ' L3';
        // a Xing/LAME side carries the exact frame count of a VBR file
        const side = chan === 3 ? 17 : 21;
        if (off + side + 4 <= buf.length) {
          const tag = buf.toString('latin1', off + side, off + side + 4);
          if (tag === 'Xing' || tag === 'Info') {
            const flags = buf.readUInt32BE(off + side + 4);
            if (flags & 1) vbr = buf.readUInt32BE(off + side + 8);
            if (flags & 4) xingsize = buf.readUInt32BE(off + side + (flags & 1 ? 12 : 8));
          }
        }
      }
      out.frames++;
      off += frameLen;
      continue;
    }
    off++;
    scanned++;
  }
  if (!out.frames) { out.error = 'no frames'; return out; }
  out.format = brand;
  out.sampleRate = sr;
  out.channels = mode;
  out.durationSec = +((vbr || out.frames) * spf / sr).toFixed(4);
  if (vbr && vbr !== out.frames) out.frameNote = 'xing=' + vbr + ' walked=' + out.frames;
  out.skippedBytes = scanned;
  return out;
}

if (require.main === module) {
  const args = process.argv.slice(2);
  if (!args.length) { console.error('usage: node tmp/mp3_info.cjs <file.mp3> [more]'); process.exit(2); }
  for (const a of args) console.log(JSON.stringify(analyse(a)));
}
module.exports = { analyse };
