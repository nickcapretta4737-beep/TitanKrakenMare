import { readFileSync, writeFileSync } from 'node:fs';
import { deflateSync, inflateSync } from 'node:zlib';
import { clamp, ease, worldSize } from './landscape.mjs';
const crcTable = Uint32Array.from({ length: 256 }, (_, initial) => {
    let bits = initial;
    for (let step = 0; step < 8; step++) bits = (bits >>> 1) ^ (bits & 1 ? 0xedb88320 : 0);
    return bits;
});

function pngChunk(type, data) {
    const buffer = Buffer.allocUnsafe(data.length + 12);
    buffer.writeUInt32BE(data.length);
    buffer.write(type, 4, 'ascii');
    data.copy(buffer, 8);
    let crc = 0xffffffff;
    for (let i = 4; i < 8 + data.length; i++) crc = crcTable[(crc ^ buffer[i]) & 255] ^ (crc >>> 8);
    buffer.writeUInt32BE((crc ^ 0xffffffff) >>> 0, 8 + data.length);
    return buffer;
}

export function image(path, width, height, paint, filterRows = false) {
    const header = Buffer.alloc(13);
    header.writeUInt32BE(width);
    header.writeUInt32BE(height, 4);
    header[8] = 8;
    header[9] = 2;
    const stride = width * 3 + 1;
    const pixels = Buffer.allocUnsafe(height * stride);
    for (let j = 0; j < height; j++) {
        pixels[j * stride] = 0;
        for (let i = 0; i < width; i++) {
            const offset = j * stride + i * 3 + 1;
            const channels = paint(i, j, width, height);
            for (let c = 0; c < 3; c++) pixels[offset + c] = clamp(Math.round(channels[c]), 0, 255);
        }
    }
    if (filterRows) {
        // Filter upwards against the untouched previous row to preserve exact RGB while compressing smooth color fields.
        for (let j = height - 1; j > 0; j--) {
            const start = j * stride;
            pixels[start] = 2;
            for (let i = start + 1; i < start + stride; i++) pixels[i] -= pixels[i - stride];
        }
    }
    writeFileSync(path, Buffer.concat([
        Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
        pngChunk('IHDR', header),
        pngChunk('IDAT', deflateSync(pixels, { level: 7 })),
        pngChunk('IEND', Buffer.alloc(0))
    ]));
}

// Inspect the RGB files emitted above. Other PNG encoders can legally use
// more chunks and filters, but these would indicate unexpected asset changes.
export function verifyPng(path, width, height) {
    const raw = readFileSync(path);
    if (!raw.subarray(0,8).equals(Buffer.from([137,80,78,71,13,10,26,10]))) throw new Error('Not a PNG: '+path);
    let pos = 8, pixels;
    for (const kind of ['IHDR', 'IDAT', 'IEND']) {
        const len = raw.readUInt32BE(pos);
        const chunk = raw.subarray(pos+8,pos+8+len);
        const end = pos+len+12;
        if (!pngChunk(kind,chunk).equals(raw.subarray(pos,end))) throw new Error('Invalid '+kind+' in '+path);
        if (kind === 'IHDR' && (chunk.readUInt32BE(0) !== width || chunk.readUInt32BE(4) !== height ||
            chunk[8] !== 8 || chunk[9] !== 2)) throw new Error('Invalid PNG format: '+path);
        if (kind === 'IDAT') pixels = inflateSync(chunk, {maxOutputLength: height*(width*3+1)});
        pos = end;
    }
    const stride = width*3+1;
    if (pos !== raw.length || pixels.length !== height * stride) throw new Error('Incorrect PNG length: '+path);
    for (let row=0; row<height; row++) {
        const offset = row*stride;
        const filter = pixels[offset];
        if (!filter) continue;
        if (filter !== 2 || !row) throw new Error('Unexpected row filter: '+path);
        for (let b=offset+1; b<offset+stride; b++) pixels[b] += pixels[b-stride];
    }
    return (i,j) => pixels.readUIntBE(j*stride+3*i+1,3);
}

export function latticeNoise(x, z, cells, seed) {
    const a = x * cells;
    const b = z * cells;
    const i = Math.floor(a);
    const j = Math.floor(b);
    const u = ease(a - i);
    const v = ease(b - j);

    function sample(column, row) {
        const cx = ((column % cells) + cells) % cells;
        const cz = ((row % cells) + cells) % cells;
        const key = Math.imul(cx + 11, 0x1f123bb5) ^ Math.imul(cz + 23, 0x735a2d97) ^ seed;
        const hash = Math.imul(key ^ (key >>> 15), 0x45d9f3b);
        return ((hash ^ (hash >>> 16)) >>> 0) / 0xffffffff - 0.5;
    }

    const lower = sample(i, j) * (1 - u) + sample(i + 1, j) * u;
    const upper = sample(i, j + 1) * (1 - u) + sample(i + 1, j + 1) * u;
    return lower * (1 - v) + upper * v;
}

export function surfacePixel(i, j, width, height) {
    return [(i / width - 0.5) * worldSize, (0.5 - j / height) * worldSize];
}

export function normalPixel(dx, dz) {
    const length = Math.hypot(dx, dz, 1);
    return [127.5 * (1 - dx / length), 127.5 * (1 - dz / length), 127.5 * (1 + 1 / length)];
}

export function blendColor(from, to, t) {
    return from.map((channel, index) => channel * (1 - t) + to[index] * t);
}


