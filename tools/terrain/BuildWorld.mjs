import { copyFileSync, readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { join, resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gzipSync, gunzipSync } from 'node:zlib';
import { worldSize, resolution, sea as oldSea, sites as oldSites, elevation as original, clamp } from './landscape.mjs';
import { verifyPng } from './png.mjs';

const world = resolve(dirname(fileURLToPath(import.meta.url)), '../../Mod/GameData/Worlds/KrakenMare');
const deep = process.argv.includes('--deep');
if (deep && (process.argv.includes('--textures-only') || process.argv.includes('--asteroids-only')))
    throw new Error('The separate deep world only generates surface tiles and copies the original orbital tiles.');
const sea = oldSea + (deep ? 20 : 0);
const terrain = join(world, deep ? 'DeepTerrain' : 'Terrain');
const sites = deep ? oldSites.map(([name,x,y,z,...rest]) =>
    [name,x,y >= oldSea ? y + 20 : y,z,...rest]) : oldSites;
const textures = join(world, 'Textures');
const tileDepth = 10;
const shale = 1 | 4;
const silt = 2 | 4;
const shaleAndSilt = shale | silt;

function terrainTileIndex(x,z) {
    return (((x >> 1) | ((z >> 1) << 2)) << 3) | (x & 1) | ((z & 1) << 2);
}

// Preserve all authored beaches and the full tidal band, including every
// original sea-level crossing. The deep floor and the rig's bench stay at
// their original height. Between the two, round off both ends of a gradual
// ramp to avoid a sudden step or sharp change of slope at the shelf edge.
function elevation(x,z) {
    const h = original(x,z);
    if (!deep || h <= 10) return h;
    if (h >= 19) return h + 20;
    const t = (h - 10) / 9;
    const edge = .18;
    const lift = t < edge ? t*t/(2*edge) :
        t > 1-edge ? 1-edge - (1-t)*(1-t)/(2*edge) : t - .5*edge;
    return h + 20*lift/(1-edge);
}

function rasterize() {
    const raw = new Uint16Array(worldSize * worldSize);
    let flooded = 0, minimum = Infinity, maximum = -Infinity;
    for (let j = 0; j < worldSize; j++) {
        for (let i = 0; i < worldSize; i++) {
            const h = elevation(i - worldSize/2, j - worldSize/2);
            if (!(h >= 2 && h <= 512)) throw new Error('Invalid terrain height '+h+' at '+i+','+j);
            minimum = Math.min(minimum, h);
            maximum = Math.max(maximum, h);
            if (h < sea) flooded++;
            raw[j*worldSize+i] = Math.round(h*resolution);
        }
    }
    console.log('Elevation '+minimum.toFixed(2)+' to '+maximum.toFixed(2)+' m, sea coverage '+(100*flooded/raw.length).toFixed(1)+'%');
    return raw;
}
function makeHeightBounds(samples) {
    const levels = [{ min: samples, max: samples, dimension: worldSize }];
    for (let level = 1; level <= tileDepth; level++) {
        const previous = levels[level - 1];
        const dimension = previous.dimension / 2;
        const min = new Uint16Array(dimension * dimension);
        const max = new Uint16Array(dimension * dimension);
        for (let z = 0; z < dimension; z++) {
            for (let x = 0; x < dimension; x++) {
                const a = 2 * (z * previous.dimension + x);
                const b = a + previous.dimension;
                const cell = z * dimension + x;
                min[cell] = Math.min(previous.min[a], previous.min[a + 1], previous.min[b], previous.min[b + 1]);
                max[cell] = Math.max(previous.max[a], previous.max[a + 1], previous.max[b], previous.max[b + 1]);
            }
        }
        levels.push({ min, max, dimension });
    }
    return levels;
}

function materialFor(h) {
    return h < (sea - 1) * resolution ? silt : h > (sea + 3.5) * resolution ? shale : shaleAndSilt;
}
// Stationeers V2 static terrain contains gzip streams. Each stream stores an
// int32 depth, the depth-first octree, then the signed int32 node checksum.
// Child indices interleave X in bit 0, Y in bit 1 and Z in bit 2.
function encodeTile(heights, easting, northing, buffer) {
    let cursor = 4;
    let checksum = 0;
    buffer.writeInt32LE(tileDepth);

    function byte(value) {
        buffer[cursor++] = value;
        checksum = Math.imul(checksum ^ value, 257);
    }

    function leaf(density, material) {
        byte(1);
        byte(density);
        byte(material);
    }

    function node(x, y, z, level) {
        const bounds = heights[level];
        const index = z * bounds.dimension + x;
        const minimum = bounds.min[index];
        const maximum = bounds.max[index];
        const size = 1 << level;
        const bottomSample = (y + 0.5) * resolution;
        const topSample = (y + size - 0.5) * resolution;
        if (bottomSample >= maximum + 2 * resolution) return leaf(0, 0);
        if (topSample <= minimum - 2 * resolution) {
            if (y + size <= 3) return leaf(255, shale);
            const surface = materialFor(minimum);
            if (surface === materialFor(maximum)) return leaf(255, surface);
        }
        if (!level) {
            const density = Math.floor(clamp(0.5 + (minimum / resolution - y - 0.5) * 0.25) * 255);
            return leaf(density, density > 0 ? materialFor(minimum) : 0);
        }
        byte(0);
        for (let child = 0; child < 8; child++) {
            checksum = Math.imul(checksum ^ child, 257);
            node(x * 2 + (child & 1), y + ((child & 2) === 0 ? 0 : size / 2),
                z * 2 + ((child >> 2) & 1), level - 1);
        }
    }    node(easting, 0, northing, tileDepth);
    if (cursor + 4 > buffer.length) throw new Error('Terrain tile exceeded its buffer.');
    buffer.writeInt32LE(checksum, cursor);
    return gzipSync(buffer.subarray(0, cursor + 4), { level: 7 });
}

function checkTerrain() {
    // Recover the last solid sample of every vertical column independently.
    // The root may be valid even if two tile files were swapped or rotated.
    const top = new Uint16Array(worldSize * worldSize);
    for (let northing = 0; northing < 4; northing++) {
        for (let easting = 0; easting < 4; easting++) {
            const tile = terrainTileIndex(easting, northing);
            const bytes = gunzipSync(readFileSync(join(terrain, `Terrain${tile}.dat`)));
            if (bytes.readInt32LE(0) !== tileDepth) throw new Error(`Wrong depth for terrain tile ${tile}.`);
            let cursor = 4;
            let checksum = 0;

            function consume() {
                const value = bytes.readUInt8(cursor++);
                checksum = Math.imul(checksum ^ value, 257);
                return value;
            }

            function readNode(depth, x, y, z, size) {
                const flag = consume();
                if (flag === 1) {
                    const density = consume();
                    const material = consume();
                    if ((density === 0 && material !== 0) || (density !== 0 && ![shale, silt, shaleAndSilt].includes(material))) {
                        throw new Error(`Invalid material in terrain tile ${tile}.`);
                    }
                    if (density >= 128) {
                        for (let j = z; j < z + size; j++) {
                            const offset = j * worldSize + x;
                            for (let k = offset; k < offset + size; k++) top[k] = Math.max(top[k], y + size);
                        }
                    }
                    return;
                }
                if (flag !== 0 || depth >= tileDepth) throw new Error(`Invalid node in terrain tile ${tile}.`);
                for (let child = 0; child < 8; child++) {
                    checksum = Math.imul(checksum ^ child, 257);
                    readNode(depth + 1, x + ((child & 1) ? size/2 : 0),
                        y + ((child & 2) ? size/2 : 0), z + ((child & 4) ? size/2 : 0), size/2);
                }
            }

            readNode(0, 1024*easting, 0, 1024*northing, 1024);
            if (cursor + 4 !== bytes.length || checksum !== bytes.readInt32LE(cursor)) {
                throw new Error(`Terrain tile ${tile} failed its node checksum.`);
            }
        }
    }
    let count = 0;
    function surface(x, z) { return top[(z + 2048) * worldSize + x + 2048]; }
    for (const [name, x, y, z, flat] of sites) {
        for (let dx = -flat; dx <= flat; dx++) for (let dz = -flat; dz <= flat; dz++) {
            if (dx*dx + dz*dz > flat*flat) continue;
            if (surface(x+dx,z+dz) !== y) throw new Error('Non-level terrain at '+name+' offset '+dx+','+dz);
            count++;
        }
        console.log(name, [x, y, z], 'flat within '+flat+' m');
    }
    for (let x = -2048; x < 2048; x += 29) for (let z = -2048; z < 2048; z += 31) {
        if (Math.abs(surface(x,z) - elevation(x,z)) > 0.53) throw new Error('Unexpected height at '+x+','+z);
        count++;
    }
    for (let x=13;x<=19;x++) for (let z=21;z<=27;z++) {
        if (surface(x,z)<sea+4) throw new Error('Submerged Blackwater drill footprint near X 16, Z 24.');
        count++;
    }
    let shore = 0;
    while (shore < 64 && surface(0,shore) >= sea) shore++;
    if (shore < 30 || shore >= 64 || surface(0,128) >= sea) throw new Error('Landing bay obstructed.');
    console.log('16 tile checksums and '+count+' surface checks passed. First submerged column +Z '+shore+' m.');
}

const verify = process.argv.includes('--verify');
const surface = deep || process.argv.includes('--surface-only');
const paint = process.argv.includes('--textures-only');
const orbital = process.argv.includes('--asteroids-only');
if (!surface && !paint) {
    const { buildAsteroidTerrain, buildField, verifyAsteroidTerrain } = await import('./OrbitalAsteroids.mjs');
    const { generateOrbitalIce } = await import('./GenerateOrbitalIce.mjs');
    const mod = resolve(world,'../../..');
    const layout = resolve(mod,'../runtime/AsteroidLayout.Generated.cs');
    const beds = join(mod,'GameData/KrakenAsteroidDeep.xml');
    if (!verify) {
        mkdirSync(terrain,{recursive:true});
        buildAsteroidTerrain(terrain,layout,beds);
    }
    generateOrbitalIce(mod,buildField(),!verify);
    verifyAsteroidTerrain(terrain,layout,beds);
    await import('./OrbitalSurvey.mjs');
}
if (orbital) process.exit(0);
if (!verify) {
    const raw = rasterize();
    if (!paint) {
        mkdirSync(terrain, { recursive: true });
        const bounds = makeHeightBounds(raw);
        const buffer = Buffer.allocUnsafe(96 * 1024 * 1024);
        for (let z = 0; z < 4; z++) for (let x = 0; x < 4; x++) {
            const file = 'Terrain' + terrainTileIndex(x, z) + '.dat';
            const bytes = encodeTile(bounds, x, z, buffer);
            writeFileSync(join(terrain, file), bytes);
            console.log(file, bytes.length);
        }
    }
    if (!surface) {
        mkdirSync(textures, { recursive: true });
        const { paintTextures } = await import('./paint.mjs');
        paintTextures(textures, raw);
    }
}
if (!paint) checkTerrain();
if (deep) {
    let copies = 0;
    for (let z = 0; z < 4; ++z) for (let x = 0; x < 4; ++x) {
        const name = 'Terrain' + (terrainTileIndex(x,z) + 2) + '.dat';
        const source = join(world, 'Terrain', name);
        const target = join(terrain, name);
        if (!verify) copyFileSync(source, target);
        if (!readFileSync(source).equals(readFileSync(target))) throw new Error('Orbital tile mismatch ' + name);
        ++copies;
    }
    console.log(copies + ' deep-world orbital tiles match the original terrain byte for byte.');
}
if (!surface) {
    for (const [n,list] of [[512,['GrainHeight','GrainNormal','GrainRoughness','Shale','Silt','SiltNormal','SiltRoughness']],
        [1024,['Minimap','ShelfNormal']], [2048,['ShelfMacro']]]) {
        for (const f of list) verifyPng(join(textures,f+'.png'),n,n);
    }
    verifyPng(join(textures,'KrakenGlobe.png'),1024,512);
    const bounds = verifyPng(join(textures,'PlayableBounds.png'),256,256);
    const deep = verifyPng(join(textures,'DeepRegions.png'),256,256);
    const palette = new Set([0x266ddc,0x2ba67d,0x7866c0,0xd65d16]);
    const found = new Set();
    for (let j=0; j<256; j++) for (let i=0; i<256; i++) {
        const edge = Math.max(Math.abs(i-128), Math.abs(j-128))*16;
        const expected = edge>=1984 ? 0xff0000 : edge>=1840 ? 0x0000ff : 0x00ff00;
        if (bounds(i,j) !== expected) throw new Error('Invalid playable bounds');
        if (!palette.has(deep(i,j))) throw new Error('Invalid deep region');
        found.add(deep(i,j));
    }
    if (found.size !== 4 || deep(128,128) !== 0xd65d16 || deep(173,84) !== 0x266ddc)
        throw new Error('Missing or displaced deep-mining region.');
    // Match RegionManager and Field-chart.html, including even ties at
    // the 8 m half-step. PNG rows count down from the north.
    const nearest = n => {
        const floor=Math.floor(n);
        return n-floor===.5 ? floor+(floor&1) : Math.round(n);
    };
    const region = (x,z) => deep(nearest((x+2048)/16),255-nearest((z+2048)/16));
    if (region(0,0)!==0xd65d16 || region(720,704)!==0x266ddc || region(7,71)!==0x266ddc)
        throw new Error('Check Kraken Landing, Knife Island and Blackwater HQ in the deep region map.');
    for (let z=20;z<=71;z++)
        if (region(5,z)!==0x266ddc) throw new Error('Discontinuous cobalt seam at bridge Z '+z);
    for (let x=13;x<=19;x++) for (let z=21;z<=27;z++)
        if (region(x,z)!==0x266ddc || elevation(x,z)<sea+4)
            throw new Error('Missing dry Blackwater drill footprint near X 16, Z 24.');
    console.log('13 RGB texture checks passed, including PNG CRCs, playable bounds and deep regions.');
}


