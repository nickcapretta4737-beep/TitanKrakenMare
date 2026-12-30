// Map coordinates are metres. +X is right and +Z is up on the chart.
// Heights are the zero crossing of the density field, not a block number.
export const worldSize = 4096, sea = 20, resolution = 64;
export const sites = [
    // name, X, Y, Z, horizontal radius of flat ground, outer blend distance
    ['Kraken Landing', 0, 26, 0, 26, 19],
    ['Amber Ridge', -736, 90, -532, 26, 154],
    ['Knife Island', 720, 64, 704, 26, 135],
    ['Beacon Point', 72, 28, 34, 16, 15],
    ['Blackwater Rig', -96, 10, 268, 16, 51],
    ['Gale Watch', -1130, 48, 840, 16, 63],
];

export function clamp(f, lo = 0, hi = 1) { return f < lo ? lo : f > hi ? hi : f; }
export function ease(f) { f = clamp(f); return f * f * (3 - 2 * f); }
export function lerp(a, b, w) { return a + (b - a) * w; }
function lower(a, b, k) {
    const t = Math.max(0, k - Math.abs(a - b));
    return Math.min(a, b) - t * t / (4 * k);
}
function higher(a, b, k) { return -lower(-a, -b, k); }

// Value noise in a rotated grid. Exact, deterministic integer hashing avoids seams at tile edges.
function g(i, j, seed) {
    let h = Math.imul(i, 0x1f123bb5) ^ Math.imul(j, 0x735a2d97) ^ seed;
    h = Math.imul(h ^ (h >>> 16), 0x45d9f3b);
    return (h ^ (h >>> 16)) * 4.656612873077393e-10;
}
export function noise(x, z, span, seed) {
    const p = (0.8 * x - 0.6 * z) / span + 0.137 * seed;
    const q = (0.6 * x + 0.8 * z) / span + 0.159 * seed;
    const i = Math.floor(p), j = Math.floor(q);
    const u = ease(p - i), v = ease(q - j);
    return lerp(lerp(g(i, j, seed), g(i + 1, j, seed), u),
        lerp(g(i, j + 1, seed), g(i + 1, j + 1, seed), u), v);
}

// Positive values measure approximate distance inland. All arms use a common
// distorted coordinate field, so the shore follows the same faults as the cliffs.
function coast(X, Z, broad, small) {
    let d = 35 - Z + 144 * Math.sin(X / 374) + 66 * Math.sin(X / 143);
    // Two west-coast sounds with narrowing, irregular headwaters.
    const west = X + 1180 + 177 * Math.sin(Z / 300) + 30 * Math.sin(Z / 89);
    const mid = X + 400 + 104 * Math.sin(Z / 212 + 1);
    const branch = X + 1340 + 0.78 * (Z + 950);
    d = lower(d, Math.abs(west) - 112 - Z * 0.082 + Math.max(0, -1550 - Z), 26);
    d = lower(d, Math.abs(mid) - 84 - Z * 0.065 + Math.max(0, -900 - Z), 33);
    d = lower(d, Math.abs(branch) - 34 + Math.max(0, Math.abs(Z + 1125) - 370), 22);
    // The eastern channel runs through the dune field into a drowned impact basin.
    const east = X - 1160 + 146 * Math.sin(Z / 187 + 0.9);
    d = lower(d, Math.abs(east) - 118 - Z * 0.077 + Math.max(0, -1050 - Z), 25);
    const r = Math.sqrt((X - 1235) ** 2 + (Z + 1230) ** 2);
    d = lower(d, r - 308, 45);
    d = higher(d, 81 - r, 16);
    // The dissected northern island chains are tilted in the same direction.
    const island = (cx, cz, rx, rz, lean) => {
        const x = (X - cx + (Z - cz) * lean) / rx, z = (Z - cz) / rz;
        return (1 - Math.sqrt(x*x + z*z)) * Math.min(rx, rz);
    };
    d = higher(d, island(-1210, 935, 365, 700, 0.53), 52);
    d = higher(d, island(-812, 680, 137, 355, 0.49), 36);
    d = higher(d, island(-387, 523, 67, 212, 0.4), 26);
    d = higher(d, island(660, 829, 213, 502, 0.45), 52);
    d = higher(d, island(355, 630, 68, 198, 0.52), 28);
    d = higher(d, island(120, 1620, 232, 523, 0.52), 60);
    d = higher(d, island(-260, 1682, 90, 260, 0.56), 46);
    d = higher(d, island(1770, 1220, 445, 797, 0.54), 80);
    d = higher(d, island(1300, 1735, 163, 690, 0.54), 28);
    // A deep inlet through each of the two large northern landmasses.
    if (Z > 210) {
        d = lower(d, Math.abs(X + 1000 + (Z - 780) * 0.59) - 55
            + Math.max(0, Z - 1170) + Math.max(0, 330 - Z), 30);
        d = lower(d, Math.abs(X - 1740 + (Z - 1100) * 0.88) - 80
            + Math.max(0, 780 - Z), 26);
    }
    return d + 21 * broad + 5.7 * small;
}

export function elevation(x, z) {
    const n = noise(x, z, 188, 349), m = noise(z, -x, 64, 751);
    const grains = noise(x, z, 23, 943), rock = noise(z, x, 9, 583);
    const X = x + 90 * noise(x, z, 324, 843) + 34 * m + 12 * grains + 3.4 * rock;
    const Z = z + 94 * n + 32 * noise(x, z, 85, 428) + 11 * noise(x, z, 27, 298);
    let d = coast(X, Z, grains, rock);
    const radial = Math.sqrt(x*x + z*z);
    // Give the starting bay a broad beach, sheltered headland and clear channel.
    if (radial < 295) {
        const beach = 44 - z + 7 * Math.sin(x / 38) + 3 * grains + rock + 2 * m;
        const cape = 39 - Math.sqrt((x - 73) ** 2 + (z - 28) ** 2 * 0.68);
        d = lerp(higher(beach, cape, 24), d, ease((radial - 128) / 167));
    }
    const ripple = noise(x, z, 4.1, 291);
    const seaFloor = 6.7 + 2.8*n + 1.4*m + 0.7*grains + 0.19*rock;
    // Highland ridges, exposed ribs and terraces. Keep the western escarpments
    // steep and fragmented, the broad eastern desert low enough to drive across.
    const upland = ease((450 - x + 170*n) / 850);
    const high = Math.max(upland, ease((z - 125) / 420));
    const near = ease((radial - 68) / 250);
    const cliff = (0.31 + 0.69 * ease((n + 0.54*m + 0.71) / 1.25)) * high * near;
    const h0 = 20 + 6.8 * ease(d / 42);
    const iceFace = cliff * (31 * ease((d - 5) / 22) + 22 * ease((d - 38) / 16));
    const strike = X + 0.48 * Z;
    const ribs = Math.abs(noise(strike, 0.36 * Z, 116, 854));
    const peaks = high * (57 + 101*(1 - ribs) ** 2 + 28*n);
    const crest = (19 + peaks + 8*m + 3*grains) * ease((d - 19) / 240) * (0.1 + 0.9*near);
    const bands = 0.77 * Math.sin(h0 * 0.4 + iceFace * 0.37 + crest * 0.34 + 1.25*n);
    const bare = 2.05 * rock + 0.66 * ripple + bands + 4.6 * grains + 7.5*m;
    const ridge = ease((d - 5) / 46) * high * near * bare;
    // Lee slopes are steep on one side of each linear dune and shallow on the other.
    const drift = (0.82*x - 0.41*z + 41*n + 9*m) * 0.108;
    const form = Math.sin(drift) + 0.34 * Math.sin(drift * 2 + 0.37);
    const dunes = (1 - high) * ease((d - 18) / 94) * (6.1 + 5.6 * form) * (1 + 0.33*grains);
    const bowl = Math.sqrt((x - 1235 + 18*m) ** 2 + (z + 1230 + 19*grains) ** 2);
    const rim = (58 + 16*m + 8*grains) * ease((d - 6) / 64) * ease((112 - Math.abs(bowl - 428)) / 89);
    const surf = (0.25 * rock + 0.1 * ripple) * near;
    let height = d < 0 ? lerp(sea, seaFloor, ease(-d / 74)) + surf : h0 + iceFace + ridge + crest + rim + dunes + surf;
    // Use a short planar slope to make the last metres to the tide line navigable.
    if (Math.abs(d) < 11) height = lerp(20 + d * 0.103 + surf, height, ease(Math.abs(d) / 11));
    for (let i = 0; i < sites.length; i++) {
        const site = sites[i], flat = site[4], width = site[5];
        const dx = x - site[1], dz = z - site[3];
        const r2 = dx*dx + dz*dz;
        if (r2 < (flat + width) ** 2) {
            const t = Math.sqrt(r2) - flat;
            // The higher starts sit on spurs with a graded approach on one side.
            // Smooth their transition into the ridge without punching a crater.
            if (i === 1 || i === 2) {
                const grade = i === 1 ? dx * 0.42 - dz * 0.031 : 0.25 * dz + dx * 0.23;
                const shoulder = site[2] + grade + 4*m + 1.1*rock;
                const wall = ease((grade + 3) / 31);
                height = lerp(shoulder, height, ease((t/width - 0.42 * (1 - wall)) / (0.58 + 0.42 * wall)));
                height = lerp(site[2], height, ease(t / 62));
            } else {
                height = lerp(site[2], height, ease(t / width));
            }
        }
    }
    return height;
}
