import { readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";

const [, , input, output] = process.argv;
if (!input || !output || resolve(input) === resolve(output)) {
    throw new Error("Usage: node GenerateTypingSounds.mjs input.knzf output.knzf");
}

const rate = 44_100;
const fullTurn = 2 * Math.PI;
const bright = [[1080, .45], [2110, .31], [3890, .16]];
const low = [[155, .58], [423, .29], [845, .19], [1580, .11]];
const rail = [[810, .22], [1550, .24], [2680, .23], [3510, .15]];

const key = render(52, -11, 0x4B4559, [
    [0, .92, 6.4, .53, bright],
    [23, .23, 4.2, .33, bright],
]);
const space = render(72, -10, 0x535041, [
    [0, .84, 9.0, .26, low],
    [5, .22, 4.9, .38, rail],
    [32, .34, 6.7, .17, low],
]);
const carriage = render(168, -9, 0x524554, [
    [0, .46, 5.1, .42, rail],
    [11, .29, 4.2, .49, rail],
    [20, .24, 3.8, .53, rail],
    [28, .22, 3.6, .47, rail],
    [35, .21, 3.5, .52, rail],
    [41, .19, 3.4, .46, rail],
    [47, .18, 3.1, .49, rail],
    [48, .25, 22, 0, [[1658, 1], [2571, .14], [3443, .10]]],
    [87, .72, 8.5, .29, low],
    [103, .20, 5.5, .17, low],
]);

const preserved = readBank(readFileSync(input));
const sounds = new Map([
    ["start.wav", preserved.get("start.wav")],
    ["key.wav", key],
    ["space.wav", space],
    ["return.wav", carriage],
    ["idle.wav", preserved.get("idle.wav")],
    ["end.wav", preserved.get("end.wav")],
]);
writeFileSync(output, packBank(sounds));

function render(milliseconds, peak, seed, strikes) {
    const frames = Math.round(rate * milliseconds / 1000);
    const samples = new Float64Array(frames);
    let random = seed;
    for (const [milliseconds, volume, decay, noiseLevel, modes] of strikes) {
        const onset = Math.round(rate * milliseconds / 1000);
        let lastNoise = 0;
        for (let i = onset; i < frames; i++) {
            const time = (i - onset) / rate;
            random = (Math.imul(random, 1664525) + 1013904223) >>> 0;
            const noise = random / 0x80000000 - 1;
            const texture = (noise - .60 * lastNoise) * noiseLevel;
            lastNoise = noise;

            let tone = 0;
            for (const [frequency, gain] of modes) {
                tone += Math.sin(fullTurn * frequency * time) * gain;
            }
            const attack = 1 - Math.exp(-time / .00025);
            const decayEnvelope = Math.exp(-time * 1000 / decay);
            samples[i] += volume * attack * decayEnvelope * (tone + texture);
        }
    }

    const tailFrames = Math.round(.007 * rate);
    let previousInput = 0;
    let previousOutput = 0;
    let magnitude = 0;
    for (let i = 0; i < frames; i++) {
        // A DC blocker and end fade keep each cue centered and quiet at its edges.
        const filtered = samples[i] - previousInput + .995 * previousOutput;
        previousInput = samples[i];
        previousOutput = filtered;
        const tail = Math.min(1, (frames - i - 1) / tailFrames);
        samples[i] = filtered * tail;
        magnitude = Math.max(magnitude, Math.abs(samples[i]));
    }
    const scale = 32767 * 10 ** (peak / 20) / magnitude;
    const wave = Buffer.alloc(44 + 2 * frames);
    wave.write("RIFF");
    wave.writeUInt32LE(wave.length - 8, 4);
    wave.write("WAVEfmt ", 8);
    wave.writeUInt32LE(16, 16);
    wave.writeUInt16LE(1, 20);
    wave.writeUInt16LE(1, 22);
    wave.writeUInt32LE(rate, 24);
    wave.writeUInt32LE(rate * 2, 28);
    wave.writeUInt16LE(2, 32);
    wave.writeUInt16LE(16, 34);
    wave.write("data", 36);
    wave.writeUInt32LE(frames * 2, 40);
    for (let i = 0; i < frames; i++) {
        wave.writeInt16LE(Math.round(samples[i] * scale), 44 + 2 * i);
    }
    return wave;
}

function readBank(bank) {
    const namesEnd = bank.length - 4;
    const namesStart = bank.readUInt32LE(namesEnd);
    const names = bank.toString("ascii", namesStart, namesEnd).split("\r\n");
    const indexLength = bank.readUInt32LE(0);
    if (names.pop() !== "" || indexLength !== 8 * names.length ||
        namesStart <= indexLength || namesStart >= namesEnd) {
        throw new Error("Invalid input KNZF index.");
    }
    let next = indexLength;
    const sounds = new Map();
    for (const [index, name] of names.entries()) {
        const offset = bank.readUInt32LE(8 * index);
        const size = bank.readUInt32LE(8 * index + 4);
        next += size;
        if (next !== offset + size || size < 44 || next > namesStart || sounds.has(name) ||
            bank.toString("ascii", offset, offset + 4) !== "RIFF" ||
            bank.toString("ascii", offset + 8, offset + 12) !== "WAVE" ||
            bank.readUInt32LE(offset + 4) !== size - 8) {
            throw new Error(`Invalid input KNZF entry ${name}.`);
        }
        sounds.set(name, bank.subarray(offset, next));
    }
    if (next !== namesStart) throw new Error("Unexpected bytes after the WAV files.");
    return sounds;
}

function packBank(sounds) {
    const index = Buffer.alloc(8 * sounds.size);
    const names = Buffer.from([...sounds.keys()].join("\r\n") + "\r\n", "ascii");
    let position = index.length;
    let i = 0;
    for (const [name, wave] of sounds) {
        if (!wave) throw new Error(`Missing preserved cue ${name}.`);
        index.writeUInt32LE(position, i * 8);
        index.writeUInt32LE(wave.length, i * 8 + 4);
        position += wave.length;
        i++;
    }
    const footer = Buffer.alloc(4);
    footer.writeUInt32LE(position);
    return Buffer.concat([index, ...sounds.values(), names, footer]);
}
