import { join } from 'node:path';
import { noise, clamp, ease, sea, resolution, worldSize } from './landscape.mjs';
import { image, latticeNoise, surfacePixel, normalPixel, blendColor } from './png.mjs';

// The chart, albedo and normals use the same raster as the terrain encoder.
// Never randomize their samples independently of the saved base terrain.
export function paintTextures(textures, grid) {
    const h = (x,z) => grid[clamp(z+2048,0,4095)*worldSize + clamp(x+2048,0,4095)] / resolution;
    image(join(textures,'Minimap.png'), 1024, 1024, (i,j,w,d) => {
        const [x,z] = surfacePixel(i,j,w,d);
        const a = h(x,z)-sea;
        const dx = (h(x+6,z)-h(x-6,z))/12, dz = (h(x,z+6)-h(x,z-6))/12;
        const sun = (0.56 * dx - 0.65 * dz + 0.67) / Math.hypot(1, dx, dz);
        if (a < 0) {
            const base = blendColor([16,33,43], [41,101,111], ease((a+16)/15));
            const foam = ease(1+a/1.9);
            return base.map(c => c + 9*(sun-0.6) + 41*foam);
        }
        const c = blendColor([170,116,73], [211,186,145], ease(a/83));
        const rgb = blendColor(c, [223,228,217], ease((a-78)/125));
        const contour = 11*ease(1-Math.abs(a%25-12.5)/1.55);
        const bank = 57*ease(1-a/4.7);
        return rgb.map(c => c*(0.69 + 0.43*sun) + bank - contour);
    },true);
    image(join(textures,'ShelfNormal.png'),1024,1024,(i,j,w,d) => {
        const [x,z] = surfacePixel(i,j,w,d);
        return normalPixel((h(x+3,z)-h(x-3,z))/6, (h(x,z+3)-h(x,z-3))/6);
    });

    image(join(textures,'ShelfMacro.png'),2048,2048,(i,j,w,d) => {
        const [x,z] = surfacePixel(i,j,w,d);
        const a = h(x,z) - sea;
        const bank = noise(x,z,68,716);
        const flecks = noise(x,z,5.2,889), fine = noise(z,x,2.1,1165);
        const warp = noise(z,x,28,901);
        const dx = (h(x+2,z)-h(x-2,z)) / 4, dz = (h(x,z+2)-h(x,z-2)) / 4;
        const slope = Math.sqrt(dx*dx+dz*dz);
        const terrain = a + 0.57 * warp + 0.22 * flecks;
        // Tar-dark gravel gives way to a narrow line of evaporites and damp shingle.
        const wet = blendColor([32,29,29], [79,65,53], ease((terrain+11)/11));
        const gravel = blendColor(wet,[168,131,86],ease((terrain+0.4)/3.5));
        const evaporite = 0.71 * ease(1-Math.abs(terrain-2.3)/1.16);
        const shingle = blendColor(gravel,[209,182,139],evaporite);
        const tholin = blendColor([88,54,38], [177,111,62], 0.5+0.28*bank + 0.19*warp + 0.16*flecks);
        const sand = blendColor(shingle, tholin, ease((terrain - 3.9 + 1.4*bank) / 7));
        // Parallel wind-carved ridges in the east lie under a dark mantle of organics.
        const dune = ease((x + 90 - 220*bank)/720)*ease((-z + 80)/300)*ease((a-10)/18);
        const wind = clamp(0.5 + dx - 0.5*dz + 0.24*bank + 0.13*warp);
        const desert = blendColor(sand, blendColor([58,40,33],[144,95,53],wind),dune);
        // Sedimentary ice is visible in cliff faces and in pale broken patches at altitude.
        const stratum = Math.sin(a*0.63 + 0.008*x + 1.18*bank + 0.63*warp);
        const seams = ease((stratum-0.42)/0.53);
        const iceCover = ease((a - 47 + 24*bank + 23*warp + 12*flecks)/107);
        const cliff = ease((slope-0.33 + 0.14*warp)/0.8) * ease((a-6)/24);
        const cover = clamp(0.69*cliff + 0.89*iceCover);
        const bright = clamp(0.51 + 0.27*bank + 0.22*warp - 0.19*seams + 0.18*flecks);
        const ice = blendColor([90,85,82],[213,211,195],bright);
        const albedo = blendColor(desert,ice,cover);
        const t = 6*bank + 6*warp + 7*flecks + 5*fine + cover*(9*stratum + 7*fine);
        return [albedo[0]+t, albedo[1]+t, albedo[2]+t];
    },true);
    detail(textures,false);
    detail(textures,true);

    paintDeepRegions(textures);
    image(join(textures, 'PlayableBounds.png'), 256, 256, (i,j,w,d) => {
        const [x,z] = surfacePixel(i,j,w,d);
        const edge = Math.max(Math.abs(x),Math.abs(z));
        return edge >= 1984 ? [255,0,0] : edge >= 1840 ? [0,0,255] : [0,255,0];
    });
    image(join(textures,'KrakenGlobe.png'),1024,512,globe,true);
}

export function paintDeepRegions(textures) {
    image(join(textures, 'DeepRegions.png'), 256, 256, (i,j,w,d) => {
        const [x,z] = surfacePixel(i,j,w,d);
        // RegionManager uses texel 127 for Z 0, one row north of
        // surfacePixel's origin. Localize that conversion to Blackwater
        // so the distant Knife Island seam and older basin borders stay put.
        const localZ = z - worldSize/d;
        const shoal = ((x-8)/36)**2 + ((localZ-56)/48)**2;
        if (shoal < 1) return [38,109,220];
        const u = (x-670 + 32*Math.sin(z/89))/420;
        const v = (z-633 + 39*Math.cos(x/157))/260;
        if (u*u + v*v < 1) return [38,109,220];
        if (x < -280 + Math.sin(z/330)*135) return [43,166,125];
        if (x > 340 + Math.sin(z/410)*174) return [120,102,192];
        return [214,93,22];
    });
}

function detail(textures,wet) {
    const n = 512;
    const relief = new Float32Array(n*n);
    const tint = new Float32Array(n*n);
    const glint = new Float32Array(n*n);
    const tile = (i,j) => relief[((j+n)%n)*n + (i+n)%n];
    for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) {
        const u = i/n, v = j/n, p = j*n+i;
        const stain = latticeNoise(u,v,11,73);
        const bend = 0.67*latticeNoise(u,v,8,589) + 0.16*latticeNoise(u,v,33,333);
        const phase = 2*Math.PI * (4*u + (wet?10:19)*v + bend);
        const wave = (0.5+0.5*Math.sin(phase))**2.65 - 0.35;
        const b = latticeNoise(u,v,62,243), c = latticeNoise(u,v,133,381);
        const grains = latticeNoise(u,v,331,47);
        const chip = ease((0.50*b+0.31*c+0.19*grains-0.084)/0.16);
        const ripple = wave*(wet?0.41:0.19)*(0.79+0.48*stain);
        relief[p] = 0.24*b + 0.22*c + 0.37*grains + ripple + 0.12*chip;
        tint[p] = 0.33*b + 0.17*c + 0.34*grains + ripple + 0.31*stain;
        glint[p] = chip;
    }
    const base = wet ? [49,42,35] : [96,70,51];
    image(join(textures,wet?'Silt.png':'Shale.png'),n,n,(i,j) => {
        const p=j*n+i, t = 59*tint[p]+11*glint[p];
        return [base[0]+t,base[1]+t+glint[p]*3,base[2]+t+glint[p]*6];
    });
    image(join(textures,wet?'SiltNormal.png':'GrainNormal.png'),n,n,(i,j) =>
        normalPixel(tile(i+1,j)-tile(i-1,j), tile(i,j+1)-tile(i,j-1)));
    image(join(textures,wet?'SiltRoughness.png':'GrainRoughness.png'),n,n,(i,j) => {
        const p=j*n+i, value = (wet?104:167) + tint[p]*66 - glint[p]*24;
        return [value,value,value];
    });
    if (!wet) image(join(textures,'GrainHeight.png'),n,n,(i,j) => {
        const value = 119+200*tile(i,j);
        return [value,value,value];
    });
}

// Equirectangular, without baked-in sunlight. The grid wraps in longitude,
// and converges to one colour at each pole to keep orbital rotations clean.
export function globe(i,j,w,d) {
    const u = i/w, v = j/(d-1);
    const polar = Math.abs(2*v - 1), fade = ease((1-polar)/0.13);
    const eddy = latticeNoise(u,v,8,674);
    const low = latticeNoise(u,v,17,318);
    const shift = 0.023*eddy + 0.012*low;
    const upper = latticeNoise(u, v*3 + shift, 12,739);
    const cloud = latticeNoise(u,v*3 + 0.063*eddy,36,452);
    const veil = latticeNoise(u, v*2 + shift,82,517);
    const bands = Math.sin(21*v+2*shift) + 0.45*Math.sin(56*v+34*shift) + 0.24*Math.sin(97*v+32*shift);
    const haze = 9*bands + fade*(18*eddy + 16*low + 12*upper + 8*cloud + 4*veil);
    const daylight = blendColor([200,132,60],[241,190,99], 0.46-0.24*Math.cos(15*v+0.1)+0.30*eddy*fade);
    const cap = ease((polar - 0.65 - 0.08*upper)/0.31);
    const shaded = blendColor(daylight,[164,117,82],0.8*cap);
    const detail = 0.87*low + 0.53*eddy + 0.35*latticeNoise(u,v,36,198) + 0.13*veil;
    const seas = ease((polar-0.58)/0.21) * fade * ease((detail-0.17)/0.24);
    const color = blendColor(shaded,[57,53,51],0.50*seas);
    return [color[0]+haze, color[1]+0.9*haze, color[2]+0.66*haze];
}
