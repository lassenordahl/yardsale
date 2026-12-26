using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

// Runs the NUnit tests compiled into this assembly without Unity: [Test], [TestCase] and
// [TestCaseSource], with fixture and per-test setup. Anything else is reported as unsupported.
//
// --list prints the cases, and --worker runs the ones whose numbers arrive on stdin, one at a time, so that
// tools/fast-tests.py can spread them over processes (the tests share static worlds and memos, so never threads).
static class FastRunner
{
    static int Main(string[] args)
    {
        var filter = args.FirstOrDefault(a => !a.StartsWith("--"));
        var verbose = args.Contains("--verbose");
        if (args.Contains("--list")) return List(filter);
        LayerBook.Open();
        if (args.Contains("--worker")) return Worker(filter);
        int passed = 0, failed = 0, skipped = 0;
        var slow = new List<(double ms, string name)>();
        var clock = Stopwatch.StartNew();
        foreach (var (type, cases) in Fixtures(filter))
        {
            object fixture = null;
            try
            {
                fixture = Activator.CreateInstance(type);
                Call(fixture, type, typeof(OneTimeSetUpAttribute));
            }
            catch (Exception error)
            {
                foreach (var test in cases) Report(test.name, "fixture setup failed: " + Unwrap(error).Message, ref failed);
                continue;
            }
            foreach (var test in cases)
            {
                if (Skipped(test.method, filter))
                {
                    skipped++;
                    continue;
                }
                if (test.arguments == null)
                {
                    skipped++;
                    Console.WriteLine($"UNSUPPORTED {test.name}");
                    continue;
                }
                var started = clock.Elapsed.TotalMilliseconds;
                try
                {
                    Run(fixture, type, test);
                    passed++;
                    if (verbose) Console.WriteLine($"PASS {test.name}");
                }
                catch (Exception error)
                {
                    var cause = Unwrap(error);
                    try { Call(fixture, type, typeof(TearDownAttribute)); } catch { }
                    if (cause is SuccessException) passed++;
                    else if (cause is IgnoreException || cause is InconclusiveException) skipped++;
                    else Report(test.name, cause.ToString(), ref failed);
                }
                slow.Add((clock.Elapsed.TotalMilliseconds - started, test.name));
            }
            try { Call(fixture, type, typeof(OneTimeTearDownAttribute)); } catch (Exception error) { Report(type.FullName, "fixture teardown failed: " + Unwrap(error).Message, ref failed); }
        }
        foreach (var (ms, name) in slow.OrderByDescending(s => s.ms).Take(3).Where(s => s.ms > 500))
            Console.WriteLine($"slowest {ms / 1000:0.0}s {name}");
        Console.WriteLine($"fast tests: {passed} passed, {failed} failed, {skipped} skipped in {clock.Elapsed.TotalSeconds:0.0}s");
        return failed == 0 ? 0 : 1;
    }

    static IEnumerable<(Type type, List<(MethodInfo method, object[] arguments, string name, object expected, bool hasExpected)> cases)> Fixtures(string filter)
    {
        foreach (var type in Assembly.GetExecutingAssembly().GetTypes().Where(t => !t.IsAbstract && t.IsClass).OrderBy(t => t.FullName))
        {
            var methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public)
                .Where(m => m.GetCustomAttributes().Any(a => a is TestAttribute || a is TestCaseAttribute || a is TestCaseSourceAttribute))
                .OrderBy(m => m.MetadataToken).ToList();
            if (methods.Count == 0) continue;
            var cases = new List<(MethodInfo method, object[] arguments, string name, object expected, bool hasExpected)>();
            foreach (var method in methods)
                foreach (var test in Cases(type, method))
                    if (filter == null || test.name.Contains(filter)) cases.Add(test);
            if (cases.Count > 0) yield return (type, cases);
        }
    }

    // An [Explicit] test runs only when the filter names it, as in NUnit.
    static bool Skipped(MethodInfo method, string filter) => method.GetCustomAttribute<IgnoreAttribute>() != null
        || (method.GetCustomAttribute<ExplicitAttribute>() != null && !(filter != null && method.Name.Contains(filter)));

    static void Run(object fixture, Type type, (MethodInfo method, object[] arguments, string name, object expected, bool hasExpected) test)
    {
        Call(fixture, type, typeof(SetUpAttribute));
        var result = test.method.Invoke(test.method.IsStatic ? null : fixture, Convert(test.method, test.arguments));
        if (test.hasExpected && !Equals(result, test.expected) && !(result is IConvertible && test.expected is IConvertible
            && System.Convert.ToDecimal(result) == System.Convert.ToDecimal(test.expected)))
            throw new AssertionException($"Expected result {test.expected} but was {result}");
        Call(fixture, type, typeof(TearDownAttribute));
    }

    static string Pack(string text) => System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text));

    static int List(string filter)
    {
        var n = 0;
        foreach (var (type, cases) in Fixtures(filter))
            foreach (var test in cases)
                Console.WriteLine($"{n++}\t{Pack(type.FullName)}\t{Pack(test.name)}");
        return 0;
    }

    // One line in: a case's number in List's order. One line out: number, passed/failed/skipped, ms, what it printed, why it failed.
    static int Worker(string filter)
    {
        var all = Fixtures(filter).SelectMany(f => f.cases.Select(test => (f.type, test))).ToList();
        var answers = Console.Out;
        Type current = null;
        object fixture = null;
        string broken = null;
        void Leave()
        {
            if (current != null && broken == null) Call(fixture, current, typeof(OneTimeTearDownAttribute));
            current = null;
        }
        for (string line; (line = Console.In.ReadLine()) != null;)
        {
            var number = int.Parse(line);
            var (type, test) = all[number];
            var printed = new System.IO.StringWriter();
            Console.SetOut(printed);
            var clock = Stopwatch.StartNew();
            string status = "passed", why = "";
            if (Skipped(test.method, filter)) status = "skipped";
            else if (test.arguments == null) { status = "skipped"; Console.WriteLine($"UNSUPPORTED {test.name}"); }
            else
            {
                if (type != current)
                {
                    try { Leave(); } catch (Exception error) { status = "failed"; why = "the fixture before this one failed its teardown: " + Unwrap(error).Message; }
                    current = type;
                    broken = null;
                    try
                    {
                        fixture = Activator.CreateInstance(type);
                        Call(fixture, type, typeof(OneTimeSetUpAttribute));
                    }
                    catch (Exception error) { broken = "fixture setup failed: " + Unwrap(error).Message; }
                }
                if (broken != null) { status = "failed"; why = broken; }
                else if (status == "passed")
                    try { Run(fixture, type, test); }
                    catch (Exception error)
                    {
                        var cause = Unwrap(error);
                        try { Call(fixture, type, typeof(TearDownAttribute)); } catch { }
                        if (cause is IgnoreException || cause is InconclusiveException) status = "skipped";
                        else if (!(cause is SuccessException)) { status = "failed"; why = cause.ToString(); }
                    }
            }
            answers.WriteLine($"{number}\t{status}\t{clock.Elapsed.TotalMilliseconds:0}\t{Pack(printed.ToString())}\t{Pack(why)}");
            answers.Flush();
        }
        try { Leave(); }
        catch (Exception error) { Console.Error.WriteLine("fixture teardown failed: " + Unwrap(error).Message); return 1; }
        return 0;
    }

    static void Report(string name, string message, ref int failed)
    {
        failed++;
        Console.WriteLine($"FAIL {name}\n  {message.Replace("\n", "\n  ")}");
    }

    static Exception Unwrap(Exception error) => error is TargetInvocationException { InnerException: { } inner } ? Unwrap(inner) : error;

    static void Call(object fixture, Type type, Type attribute)
    {
        foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            if (method.GetCustomAttribute(attribute) != null) method.Invoke(method.IsStatic ? null : fixture, null);
    }

    static IEnumerable<(MethodInfo method, object[] arguments, string name, object expected, bool hasExpected)> Cases(Type type, MethodInfo method)
    {
        var name = $"{type.FullName}.{method.Name}";
        var parameters = method.GetParameters();
        if (method.GetCustomAttribute<TestAttribute>() is { } plain)
            yield return (method, parameters.Length == 0 ? new object[0] : null, name, plain.ExpectedResult, plain.HasExpectedResult);
        foreach (var testCase in method.GetCustomAttributes<TestCaseAttribute>())
            yield return (method, testCase.Arguments, $"{name}({string.Join(",", testCase.Arguments)})", testCase.ExpectedResult, testCase.HasExpectedResult);
        foreach (var source in method.GetCustomAttributes<TestCaseSourceAttribute>())
        {
            var owner = source.SourceType ?? type;
            var member = owner.GetMember(source.SourceName, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault();
            var instance = Activator.CreateInstance(owner);
            var items = member switch
            {
                FieldInfo field => field.GetValue(instance),
                PropertyInfo property => property.GetValue(instance),
                MethodInfo factory => factory.Invoke(instance, null),
                _ => null
            } as IEnumerable;
            if (items == null) { yield return (method, null, name, null, false); continue; }
            foreach (var item in items)
            {
                var data = item as TestCaseData;
                var arguments = data != null ? data.Arguments : item as object[] ?? new[] { item };
                yield return (method, arguments, $"{name}({string.Join(",", arguments)})", data?.ExpectedResult, data?.HasExpectedResult ?? false);
            }
        }
    }

    static object[] Convert(MethodInfo method, object[] arguments)
    {
        var parameters = method.GetParameters();
        var converted = new object[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var value = i < arguments.Length ? arguments[i] : parameters[i].DefaultValue;
            var target = parameters[i].ParameterType;
            if (value != null && !target.IsInstanceOfType(value))
                value = target.IsEnum ? Enum.ToObject(target, value) : System.Convert.ChangeType(value, Nullable.GetUnderlyingType(target) ?? target);
            converted[i] = value;
        }
        return converted;
    }
}
