import { buildField } from './OrbitalAsteroids.mjs';
import { deepIceFor, iceFor } from './OrbitalIce.mjs';
import { readFileSync, writeFileSync } from 'node:fs';

const bodies = buildField();
const distance = r => Math.hypot(r.center[0],r.center[2]);
bodies.sort((a,b) => distance(a) - distance(b));
const lines = [
    '# Kraken Mare orbital survey',
    '',
    '## First flight',
    '',
    'The table starts with the rocks closest to the vertical line above Kraken Landing. Coordinates are in metres. Y is altitude. The approach points are in free space, 48 m above the centre of each unmined landing shelf. Slow down before descending. The map can change as players dig or build.',
    '',
    'Whitecaps is the closest source of uranium. Fly to Krill for copper, silicon and silver or to Fluke for nickel, cobalt and gold. Each asteroid has small patches of water ice, oxite, volatiles and nitrice plus five other ice varieties.',
    '',
    '## Where to mine',
    '',
    'Use the Deep Miner Cartridge to survey the upper face. Choose an intact section of rock at least six metres thick under the entire drill. The drill stops near the core. A completed cycle has a 25% chance to produce one of the three listed ices. Otherwise the machine delivers dirty ore. The metals are listed in descending order of their share of that mix.',
    '',
    '| Asteroid | Approach X, Y, Z | Metals | Deep ice |',
    '| --- | --- | --- | --- |'
];
for (const rock of bodies) {
    const point = [rock.center[0], Math.ceil(rock.shelf + 48), rock.center[2]].join(', ');
    const metals = Object.entries(rock.ores).sort((a,b) => b[1]-a[1]).map(([name]) => name).join(', ');
    const ice = deepIceFor(rock).map(item => item.label).join(', ');
    lines.push('| '+rock.name+' | '+point+' | '+metals+' | '+ice+' |');
}
lines.push('','## Mixed space ice','','Each numbered mix below lists moles in one unit of space ice. A pure ice or ordinary mineral retains its standard composition.','',
    '| Survey label | Composition |','| --- | --- |');
const byId = new Map(bodies.flatMap(body => iceFor(body).filter(i => i.gas).map(i => [i.id,i])));
for (const item of [...byId.values()].sort((a,b) => a.id.localeCompare(b.id))) {
    const contents = Object.entries(item.gas).map(([name,value]) => {
        if (name === 'TemperatureC') return value+' °C';
        if (name === 'Volatiles') name = 'Methane';
        return value+' mol '+name.replace(/([a-z])([A-Z])/g,'$1 $2').toLowerCase();
    });
    lines.push('| '+item.label+' | '+contents.join(', ')+' |');
}
const survey = lines.join('\n')+'\n';
const file = new URL('OrbitalSurvey.md', import.meta.url);
if (process.argv.includes('--verify')) {
    if (readFileSync(file,'utf8').replaceAll('\r','') !== survey) throw new Error('Outdated orbital survey.');
} else writeFileSync(file,survey);
