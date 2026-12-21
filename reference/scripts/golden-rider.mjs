// The rider on the test strips (src/skier/ride/strips.mjs).
// goldens/rider-report.json: strips.report() for each ski, exactly as ski-feel.mjs prints it.
// goldens/rider-traces.json: scripted runs, each 20 s at the strips' 1/60 s frame, sampled every 0.1 s (every 6th
// frame, after the step): t, x, y, z, yaw, speed, edge, sink, pitch, wobble, grounded, crashed; plus every event with
// the frame it came on. The scenario inputs are mirrored by name in unity/Assets/Ski/Tests/Sim/RiderTraces.cs:
// keep the two in step.
import {writeFileSync} from 'node:fs'
import {report, run, plane, powderPlane, kicker, profile} from '../web/src/skier/ride/strips.mjs'
import {SKI_IDS} from '../web/src/skier/ride/skis.mjs'

const DEG = Math.PI / 180
const reports = Object.fromEntries(SKI_IDS.map((ski) => [ski, report({ski})]))
writeFileSync(new URL('../goldens/rider-report.json', import.meta.url), JSON.stringify(reports, null, 1) + '\n')

// Alternating held turns, switching every `period` seconds.
const alternate = (t, period) => (Math.floor(t / period) % 2 ? -1 : 1)

export const SCENARIOS = {
  'carve-s': {terrain: () => plane(15), start: {speed: 8}, input: (t) => ({steer: alternate(t, 1.4)})},
  'carve-s-race': {terrain: () => plane(15), ski: 'race', start: {speed: 8}, input: (t) => ({steer: alternate(t, 1.1)})},
  'slide-stop': {terrain: () => plane(18), input: (t) => (t < 4 ? {} : {slide: 1, steer: 1})},
  'tuck': {terrain: () => plane(25), input: () => ({tuck: true})},
  'kicker-pop-spin': {
    terrain: () => kicker(22),
    input: (t, st) => st.grounded
      ? {crouch: st.p[2] > 38 && st.p[2] < 49.8}
      : st.airTime > 0.05 && st.airTime < 1.05 ? {steer: 1, tuck: true} : {},
  },
  'kicker-backflip': {terrain: () => kicker(22), input: (t, st) => (!st.grounded && st.airTime > 0.05 && st.airTime < 1.05 ? {flip: 1, tuck: true} : {})},
  'powder-turns': {terrain: () => powderPlane(25), start: {speed: 6}, input: (t) => ({steer: alternate(t, 1.2)})},
  'powder-turns-wide': {terrain: () => powderPlane(25), ski: 'powder', start: {speed: 6}, input: (t) => ({steer: alternate(t, 1.2)})},
  'tree': {terrain: () => plane(20, {solids: [{x: 0, z: 40, r: 0.3}]})},
  'flick': {
    terrain: () => plane(18),
    input: (() => { let done = false; return (t, st) => (!done && st.grounded && st.speed > 12 ? ((done = true), {jump: {power: 1, side: 1}}) : {tuck: done && !st.grounded}) })(),
  },
  'skate-pole': {terrain: () => plane(0), input: (t) => ({pole: t % 1.5 < 1 / 60})},
  'hike': {terrain: () => plane(12), start: {yaw: Math.PI}, input: (t) => ({hike: t < 12, steer: t > 6 && t < 7 ? 1 : 0})},
  'wavy': {terrain: () => profile((z) => -0.3 * z + Math.sin(z / 4)), input: (t) => ({steer: Math.sin(t * 2)})},
  'landing-backseat': {
    terrain: () => kicker(22),
    feel: {assistDeg: 0},
    input: (() => { let set = false; return (t, st) => {
      if (!st.grounded && st.airTime > 0.4 && !set) { set = true; st.yaw += 60 * DEG }
      if (set && !st.grounded) { st.spinRate = 0; st.pitchRate = 0; st.tricked = true }
      return {}
    } })(),
  },
}

const traces = {}
for (const [name, sc] of Object.entries(SCENARIOS)) {
  const samples = [], events = []
  let frame = 0
  const record = (s, log) => {
    frame++
    for (const e of log.events.splice(0)) events.push({frame, ...e, landing: undefined})
    if (frame % 6 === 0 || s.crashed)
      samples.push([frame, s.p[0], s.p[1], s.p[2], s.yaw, s.speed, s.edge, s.sink, s.pitch, s.wobble, s.grounded ? 1 : 0, s.crashed ? 1 : 0])
  }
  // run() checks for a crash before calling until, so the crash frame is recorded after it returns.
  const {s, log} = run(sc.terrain(), {
    seconds: 20, ski: sc.ski, start: sc.start, feel: sc.feel, input: sc.input ?? (() => ({})),
    until: (s, log) => { record(s, log); return false },
  })
  if (s.crashed) record(s, log)
  traces[name] = {samples, events}
}
writeFileSync(new URL('../goldens/rider-traces.json', import.meta.url), JSON.stringify(traces) + '\n')
console.log(Object.entries(traces).map(([k, v]) => `${k}: ${v.samples.length} samples, ${v.events.map((e) => e.type + (e.quality ? ':' + e.quality : '') + (e.reason ? ':' + e.reason : '')).join(' ')}`).join('\n'))
