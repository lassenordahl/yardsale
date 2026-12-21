// Writes unity/Assets/Ski/Sim/Ride/Feel.cs from feel.mjs, so the C# table cannot drift from the JS one.
// Run from reference/: node scripts/gen-feel-cs.mjs
import {writeFileSync} from 'node:fs'
import {FEEL} from '../web/src/skier/ride/feel.mjs'

const pascal = (k) => k[0].toUpperCase() + k.slice(1)
const num = (v) => { const s = String(v); return /[.eE]/.test(s) ? s : s + '.0' }
const str = (s) => JSON.stringify(s)
const keys = Object.keys(FEEL)
const out = `// Generated from reference/web/src/skier/ride/feel.mjs by reference/scripts/gen-feel-cs.mjs. Do not edit by hand.
// Every number that decides how the skier feels, in one table (feel.mjs FEEL). Units are the character's metres and
// seconds; the mountain draws a metre as Units.Metre.
using System;

namespace Ski.Sim.Ride
{
    /// <summary>One entry of the feel table: its key in feel.mjs, default, panel range and tooltip.</summary>
    public sealed class FeelDef
    {
        public readonly string Key, Group, About;
        public readonly double V, Min, Max, Step;
        public readonly Func<Feel, double> Get;
        public readonly Action<Feel, double> Set;

        public FeelDef(string key, double v, double min, double max, double step, string group, string about, Func<Feel, double> get, Action<Feel, double> set)
        {
            Key = key; V = v; Min = min; Max = max; Step = step; Group = group; About = about; Get = get; Set = set;
        }
    }

    /// <summary>The feel numbers the rider reads (feel.mjs feelDefaults()).</summary>
    public sealed class Feel
    {
${keys.map((k) => `        public double ${pascal(k)} = ${num(FEEL[k].v)};`).join('\n')}

        public static readonly FeelDef[] Table =
        {
${keys.map((k) => { const d = FEEL[k]; return `            new FeelDef(${str(k)}, ${num(d.v)}, ${num(d.min)}, ${num(d.max)}, ${num(d.step)}, ${str(d.group)},\n                ${str(d.about)},\n                f => f.${pascal(k)}, (f, v) => f.${pascal(k)} = v),` }).join('\n')}
        };

        public static readonly string[] Groups = { ${[...new Set(Object.values(FEEL).map((d) => d.group))].map(str).join(', ')} };

        public static Feel Defaults() => new Feel();

        public Feel Clone() => (Feel)MemberwiseClone();

        public static FeelDef Find(string key)
        {
            foreach (var d in Table)
                if (d.Key == key) return d;
            return null;
        }

        /// <summary>A copy with some numbers replaced by key, as <c>{ ...feelDefaults(), ...feel }</c>.</summary>
        public Feel With(params (string key, double value)[] changes)
        {
            var f = Clone();
            foreach (var (key, value) in changes)
                (Find(key) ?? throw new ArgumentException("No feel number " + key)).Set(f, value);
            return f;
        }
    }
}
`
writeFileSync(new URL('../../unity/Assets/Ski/Sim/Ride/Feel.cs', import.meta.url), out)
console.log(`Feel.cs: ${keys.length} numbers`)
