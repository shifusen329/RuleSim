using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using WrathCombo.CustomRules;

var pass = 0;
var fail = 0;

void Check(string name, bool ok, string detail = "")
{
    if (ok) pass++;
    else
    {
        fail++;
        Console.WriteLine($"FAIL {name} {detail}");
    }
}

#region Fakes

var actions = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
    { ["Senei"] = 1, ["Gekko"] = 2, ["Jinpu"] = 3, ["Hakaze"] = 4, ["Gyofu"] = 5 };
var statuses = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
    { ["Tendo"] = 10, ["Buffs.Tendo"] = 10 };
double kenki = 40;
var buffs = new HashSet<uint>();
var symbols = new FakeSymbols(actions, statuses, new() { ["Kenki"] = () => kenki });

double B(bool b) => b ? 1 : 0;
var functions = new Dictionary<string, RuleFunction>(StringComparer.OrdinalIgnoreCase);
void Fn(string name, ParamKind[] p, int req, Func<RuleArg[], Func<double>> bind) =>
    functions[name] = new RuleFunction(name, p, req, bind, "");
Fn("buff", [ParamKind.Status], 1, a => { var id = a[0].Id; return () => B(buffs.Contains(id)); });
Fn("id", [ParamKind.Action], 1, a => { double id = a[0].Id; return () => id; });
Fn("gauge", [ParamKind.Gauge], 1, a => a[0].Value!);
Fn("justUsed", [ParamKind.Action, ParamKind.Number], 1, a =>
{
    var s = a[1].Value; return () => s is null ? 3 : s();
});
Fn("if", [ParamKind.Number, ParamKind.Number, ParamKind.Number], 3, a =>
{
    Func<double> t = a[0].Value!, x = a[1].Value!, y = a[2].Value!;
    return () => RuleCompiler.Truthy(t()) ? x() : y();
});
Fn("boom", [], 0, _ => () => throw new InvalidOperationException("boom"));
Fn("nameLen", [ParamKind.Name], 1, a => { var n = a[0].Name!; return () => n.Length; });
Fn("gcd", [], 0, _ => () => 2.5);
// As RuleBuiltins' (for the truth tables of rule files that use them).
Fn("min", [ParamKind.Number, ParamKind.Number], 2, a => { Func<double> x = a[0].Value!, y = a[1].Value!; return () => Math.Min(x(), y()); });
Fn("max", [ParamKind.Number, ParamKind.Number], 2, a => { Func<double> x = a[0].Value!, y = a[1].Value!; return () => Math.Max(x(), y()); });

var deferredErrorChecks = new List<(string, string, string)>();
void ErrorContainsLater(string name, string src, string expected) => deferredErrorChecks.Add((name, src, expected));

double Eval(string src, Dictionary<string, string>? defines = null) =>
    new RuleCompiler(functions, symbols, defines).Compile(src)();

string Error(string src, Dictionary<string, string>? defines = null)
{
    try
    {
        var c = new RuleCompiler(functions, symbols, defines);
        if (defines is not null)
            foreach (var d in defines.Keys) c.GetDefine(d);
        c.Compile(src);
        return "(no error)";
    }
    catch (RuleCompileException e) { return e.Message; }
}

#endregion

#region Expression language

Check("precedence", Eval("1 + 2 * 3 == 7") == 1);
Check("left assoc -", Eval("10 - 2 - 3") == 5);
Check("left assoc /", Eval("8 / 2 / 2") == 2);
Check("&& over ||", Eval("1 || 0 && 0") == 1);
Check("parens", Eval("(1 || 0) && 0") == 0);
Check("unary not", Eval("!0 && 1") == 1);
Check("not binds tight", Eval("!1 == 0") == 1);
Check("unary minus", Eval("-2 < 1") == 1);
Check("decimal", Eval("0.5 + .25 == 0.75") == 1);
Check("true/false", Eval("true && !false") == 1);
Check("short-circuit &&", Eval("0 && boom") == 0);
Check("short-circuit ||", Eval("1 || boom") == 1);
Check("zero-arg call parens", Eval("gcd() * 2 == gcd * 2") == 1);
Check("optional arg omitted", Eval("justUsed(Senei)") == 3);
Check("optional arg given", Eval("justUsed(Senei, gcd * 3)") == 7.5);
Check("numeric action id", Eval("id(42)") == 42);
Check("case-insensitive", Eval("ID(senei) == Id(SENEI)") == 1);
Check("qualified status", Eval("buff(Buffs.Tendo) == buff(Tendo)") == 1);
Check("if()", Eval("if(1, 25, 0) + if(0, 50, 7)") == 32);
Check("name argument passed as text", Eval("nameLen(LightOfJudgment)") == 15 && Eval("nameLen(Senei)") == 5);
ErrorContainsLater("name argument must be a bare name", "nameLen(1 + 1)", "expects a name");

buffs.Add(10);
Check("buff live", Eval("buff(Tendo)") == 1);
buffs.Clear();
Check("buff live after change", Eval("buff(Tendo)") == 0);

var gaugeExpr = new RuleCompiler(functions, symbols).Compile("gauge(Kenki) >= 50");
kenki = 40;
Check("gauge live 40", gaugeExpr() == 0);
kenki = 75;
Check("gauge live 75", gaugeExpr() == 1);

var defs = new Dictionary<string, string> { ["a"] = "b + 1", ["b"] = "2", ["spare"] = "gauge(Kenki) - if(buff(Tendo), 25, 0)" };
Check("defines nest", Eval("a * 2", defs) == 6);
Check("define case-insensitive", Eval("A + B", defs) == 5);
kenki = 60; buffs.Add(10);
Check("define with gauge", Eval("spare", defs) == 35);
buffs.Clear();

#endregion

#region Error messages

void ErrorContains(string name, string src, string expected, Dictionary<string, string>? d = null)
{
    var msg = Error(src, d);
    Check(name, msg.Contains(expected, StringComparison.OrdinalIgnoreCase), $"-> \"{msg}\"");
}

foreach (var (n, s, e) in deferredErrorChecks) ErrorContains(n, s, e);
ErrorContains("unknown action", "id(Nope)", "Unknown action 'Nope'");
ErrorContains("bare action", "Senei && 1", "'Senei' is an action");
ErrorContains("bare status", "Tendo", "'Tendo' is a status");
ErrorContains("unknown name", "kenkii > 1", "Unknown name 'kenkii'");
ErrorContains("unknown function", "foo(1)", "Unknown function 'foo'");
ErrorContains("arity", "id()", "takes 1 argument");
ErrorContains("arity optional", "justUsed(Senei, 1, 2)", "takes 1-2 arguments");
ErrorContains("needs args", "id + 1", "needs arguments");
ErrorContains("single =", "gcd = 1", "Use '=='");
ErrorContains("single &", "1 & 1", "Use '&&'");
ErrorContains("chained cmp", "1 < 2 < 3", "can't be chained");
ErrorContains("gauge field", "gauge(Kenkii)", "not a gauge field");
ErrorContains("unclosed", "(1 + 2", "Expected ')'");
ErrorContains("trailing", "1 2", "Unexpected '2'");
ErrorContains("empty", "   ", "empty");
ErrorContains("column", "1 + $", "column 5");
ErrorContains("action arg kind", "id(1 + 1)", "expects an action");
ErrorContains("define cycle", "a", "Define cycle", new() { ["a"] = "b", ["b"] = "a" });
ErrorContains("define error names innermost", "x", "In define 'y'", new() { ["x"] = "y + 1", ["y"] = "nope" });

#endregion

#region Rule sets

var runtime = new FakeRuntime { Hooks = { [4] = 5 } };
var errors = new List<string>();
var file = new RuleSetFile
{
    Job = "SAM",
    Replaces = ["Hakaze", "Gyofu"],
    Define = new() { ["tendo"] = "buff(Tendo)" },
    Rules =
    [
        new RuleFile { Name = "Senei", Action = "Senei", Weave = true, When = "tendo" },
        new RuleFile { Name = "Off", Action = "Jinpu", Enabled = false },
        new RuleFile { Name = "Throws", Action = "Jinpu", When = "boom" },
        new RuleFile { Name = "Gekko", Action = "Gekko" },
        new RuleFile { Name = "Starter", Action = "Hakaze", Hook = true },
    ],
};
var set = RuleSetCompiler.Compile(file, "test", symbols, _ => functions, errors);
Check("compiles", set is not null && errors.Count == 0, string.Join("; ", errors));
Check("replaces resolved", set!.Replaces.SetEquals([4u, 5u]));

buffs.Add(10);
runtime.Ready = [1, 2, 3, 4, 5];
runtime.Weave = false;
var result = set.Evaluate(4, runtime);
Check("no weave -> skips oGCD", set.LastStatus[0] == RuleStatus.NoWeaveWindow);
Check("disabled", set.LastStatus[1] == RuleStatus.Disabled);
Check("throwing rule -> error, continues", set.LastStatus[2] == RuleStatus.Error && set.LastError!.Contains("boom"));
Check("first ready rule fires", result == 2 && set.LastStatus[3] == RuleStatus.Fired && set.LastFired == 3);
Check("rules below not reached", set.LastStatus[4] == RuleStatus.NotReached);

runtime.Weave = true;
runtime.WeaveCalls = 0;
Check("weave -> oGCD fires", set.Evaluate(4, runtime) == 1);
Check("canWeave asked once", runtime.WeaveCalls == 1, $"calls={runtime.WeaveCalls}");

buffs.Clear();
runtime.Ready = [1, 4, 5];
result = set.Evaluate(4, runtime);
Check("condition false", set.LastStatus[0] == RuleStatus.ConditionFalse);
Check("not ready", set.LastStatus[3] == RuleStatus.NotReady);
Check("hook applied", result == 5 && set.LastResult == 5);

runtime.Ready = [];
Check("nothing fires -> 0 (pass)", set.Evaluate(4, runtime) == 0 && set.LastFired == -1);

errors.Clear();
var broken = new RuleSetFile
{
    Job = "SAM",
    Replaces = ["Nope"],
    Define = new() { ["bad"] = "gauge(Nope)" },
    Rules = [new RuleFile { Action = "Missing" }, new RuleFile { Action = "Gekko", When = "1 +" }, new RuleFile { When = "1" }],
};
Check("broken set -> null", RuleSetCompiler.Compile(broken, "b", symbols, _ => functions, errors) is null);
Check("all errors collected", errors.Count == 5, string.Join(" | ", errors));

errors.Clear();
file.When = "buff(Tendo)";
var gated = RuleSetCompiler.Compile(file, "gated", symbols, _ => functions, errors)!;
runtime.Ready = [1, 2, 3, 4, 5];
buffs.Clear();
Check("set when false -> pass", gated.Evaluate(4, runtime) == 0 && gated.LastInactive && gated.LastFired == -1);
buffs.Add(10);
Check("set when true -> runs", gated.Evaluate(4, runtime) != 0 && !gated.LastInactive);
file.When = "nope";
errors.Clear();
Check("bad set when -> error", RuleSetCompiler.Compile(file, "bad", symbols, _ => functions, errors) is null && errors.Any(e => e.StartsWith("when:")), string.Join(" | ", errors));
file.When = null;

errors.Clear();
var layered = RuleSetCompiler.Compile(new RuleSetFile { Job = "SAM", Layer = true, Replaces = ["Hakaze"], Rules = [new RuleFile { Action = "Senei" }] }, "layer", symbols, _ => functions, errors)!;
Check("layer flag kept", layered is not null && layered.Layer && !set.Layer, string.Join(" | ", errors));

// Targets: parsed per rule, applied through the runtime when the rule fires.
errors.Clear();
var targeted = RuleSetCompiler.Compile(new RuleSetFile
{
    Job = "SAM", Replaces = ["Hakaze"],
    Rules =
    [
        new RuleFile { Name = "Heal", Action = "Senei", Target = "Heal", When = "buff(Tendo)" },
        new RuleFile { Name = "Tank", Action = "Gekko", Target = "tank" },
        new RuleFile { Name = "Plain", Action = "Jinpu" },
    ],
}, "targets", symbols, _ => functions, errors)!;
Check("targets compile", targeted is not null && errors.Count == 0, string.Join(" | ", errors));
Check("target parsed (case-insensitive)", targeted!.Rules[0].Target is [{ Kind: RuleTarget.Heal }] && targeted.Rules[1].Target is [{ Kind: RuleTarget.Tank }] && targeted.Rules[2].Target.Length == 0 && targeted.Rules[2].TargetSource is null);
runtime.Ready = [1, 2, 3]; runtime.Weave = true; runtime.Retargets.Clear();
buffs.Clear();
Check("target rule fires through Retarget", targeted.Evaluate(4, runtime) == 2 && runtime.Retargets is [(2, 4, RuleTarget.Tank)]);
runtime.Ready = [3];
Check("untargeted rule skips Retarget", targeted.Evaluate(4, runtime) == 3 && runtime.Retargets.Count == 1);
// A target list that finds nobody skips the rule (status NoTarget) and the next rule runs.
runtime.Ready = [2, 3]; runtime.Retargets.Clear(); runtime.NoTargetFor.Add(RuleTarget.Tank);
Check("target that finds nobody skips the rule", targeted.Evaluate(4, runtime) == 3 && targeted.LastStatus[1] == RuleStatus.NoTarget && targeted.LastFired == 2);
runtime.NoTargetFor.Clear();
errors.Clear();
Check("unknown target -> error", RuleSetCompiler.Compile(new RuleSetFile { Job = "SAM", Replaces = ["Hakaze"], Rules = [new RuleFile { Action = "Senei", Target = "nearest" }] }, "t", symbols, _ => functions, errors) is null
                                 && errors.Any(e => e.Contains("unknown target 'nearest'")), string.Join(" | ", errors));
Check("RuleTargets synonyms", RuleTargets.TryParse("lowestHp", symbols, out var lt, out _) && lt is [{ Kind: RuleTarget.Lowest }]
                              && RuleTargets.TryParse("", symbols, out var ct, out _) && ct.Length == 0
                              && RuleTargets.TryParse("current", symbols, out var ct2, out _) && ct2.Length == 0
                              && !RuleTargets.TryParse("x", symbols, out _, out _));
// Target lists with filters: "tank !shield, self !Tendo, dps".
Check("target list parses", RuleTargets.TryParse("tank !shield, self !Tendo, DPS Buffs.Tendo", symbols, out var chain, out var chainErr)
                            && chain.Length == 3 && chain[0].Kind == RuleTarget.Tank && chain[0].Filters is [{ Negate: true, AnyShield: true }]
                            && chain[1].Kind == RuleTarget.Self && chain[1].Filters is [{ Negate: true, StatusId: 10, AnyShield: false }]
                            && chain[2].Kind == RuleTarget.Dps && chain[2].Filters is [{ Negate: false, StatusId: 10 }], chainErr ?? "");
Check("target list: unknown status", !RuleTargets.TryParse("tank !Nope", symbols, out _, out var e1) && e1!.Contains("unknown status 'Nope'"), e1 ?? "");
Check("target list: current alone", !RuleTargets.TryParse("current, self", symbols, out _, out var e2) && e2!.Contains("'current'"), e2 ?? "");
Check("target list: dot(4)", RuleTargets.TryParse("dot(4)", symbols, out var dot4, out _) && dot4[0].Kind == RuleTarget.Dot && dot4[0].MaxEnemies == 4);
Check("target list: dot alone has no enemy limit", RuleTargets.TryParse("dot", symbols, out var dot0, out _) && dot0[0].Kind == RuleTarget.Dot && dot0[0].MaxEnemies == 0);
Check("target list: dot(0) refused", !RuleTargets.TryParse("dot(0)", symbols, out _, out var e3) && e3!.Contains("dot needs"), e3 ?? "");
// `enemy` (2026-11-01): your hostile hard target, so a ground action (Earthly Star) goes where the boss stands; "hostile" too.
Check("target list: enemy, self", RuleTargets.TryParse("enemy, self", symbols, out var enemySelf, out _) && enemySelf is [{ Kind: RuleTarget.Enemy }, { Kind: RuleTarget.Self }]
                                  && RuleTargets.TryParseKind("hostile", out var hostileKind) && hostileKind == RuleTarget.Enemy
                                  && RuleTargets.Names.Contains("enemy"));
Check("target list: midway, self (halfway to the hostile target, for a ground action)", RuleTargets.TryParse("midway, self", symbols, out var midSelf, out _) && midSelf is [{ Kind: RuleTarget.Midway }, { Kind: RuleTarget.Self }]
                                  && RuleTargets.TryParseKind("halfway", out var halfKind) && halfKind == RuleTarget.Midway && RuleTargets.Names.Contains("midway"));
errors.Clear();
var chained = RuleSetCompiler.Compile(new RuleSetFile { Job = "SAM", Replaces = ["Hakaze"], Rules = [new RuleFile { Action = "Senei", Target = " tank !shield, self " }] }, "c", symbols, _ => functions, errors)!;
Check("chained target compiles and keeps its source", chained is not null && chained.Rules[0].Target.Length == 2 && chained.Rules[0].TargetSource == "tank !shield, self", string.Join(" | ", errors));

#endregion

Console.WriteLine($"Unit: {pass} passed, {fail} failed");

#region End to end against the built plugin

var buildDir = args[0];
var hooksDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"XIVLauncher\addon\Hooks\dev");
AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    foreach (var dir in new[] { buildDir, hooksDir })
    {
        var path = Path.Combine(dir, name.Name + ".dll");
        if (File.Exists(path)) return ctx.LoadFromAssemblyPath(path);
    }
    return null;
};

var wrath = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(buildDir, "WrathCombo.dll"));
var engine = wrath.GetType("WrathCombo.CustomRules.RuleEngine", true)!;
var compileText = engine.GetMethod("CompileText", BindingFlags.NonPublic | BindingFlags.Static)!;

object Load(string text, string path) => compileText.Invoke(null, [text, path])!;
T Prop<T>(object o, string name) => (T)o.GetType().GetProperty(name)!.GetValue(o)!;
List<string> Errors(object loaded) => Prop<IReadOnlyList<string>>(loaded, "Errors").ToList();

var e2eFail = 0;
void E2E(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name} {detail}");
    if (!ok) e2eFail++;
}

var samPath = args[1];
var sam = Load(File.ReadAllText(samPath), samPath);
var samErrors = Errors(sam);
E2E("SAM.json compiles", samErrors.Count == 0, string.Join(" | ", samErrors));
var samSet = sam.GetType().GetProperty("Set")!.GetValue(sam);
if (samSet is not null)
{
    var rules = ((IEnumerable)samSet.GetType().GetProperty("Rules")!.GetValue(samSet)!).Cast<object>().ToList();
    var ids = rules.ToDictionary(r => Prop<string>(r, "Name"), r => Prop<uint>(r, "ActionId"));
    E2E("rule count", rules.Count == 29, $"({rules.Count})");   // 23 since the auto-target rule (2026-10-28); 29 with the Meikyo guards (2026-12-21)
    E2E("Senei id", ids["Senei"] == 16481);
    E2E("role TrueNorth id", ids["True North"] == 7546);
    E2E("Iaijutsu id", ids["Higanbana"] == 7867);
    E2E("starter is Hakaze", ids["Combo starter"] == 7477);
    var replaces = (HashSet<uint>)samSet.GetType().GetProperty("Replaces")!.GetValue(samSet)!;
    E2E("replaces Hakaze+Gyofu", replaces.SetEquals([7477u, 36963u]));
    var defines = ((IEnumerable)samSet.GetType().GetProperty("Defines")!.GetValue(samSet)!).Cast<object>().Count();
    // 8 rotation defines + optBurstTrashHp and holdBurst (2026-10-21 trash burst hold).
    E2E("defines compiled", defines == 13, $"({defines})");   // 11 with optAutoTarget (2026-10-28); 13 with meikyoNow and meikyoFull (2026-12-21)
    // 2026-12-21 (user: "check the SAM logs and investigate wasted Gyofu uses under Meikyo"): 21 Gyofus under Meikyo in the
    // user's logs of Dec 10-20 (RuleSim scripts/sam_meikyo_gyofu.py), each a stack for no Sen. Three ways in: every Sen held
    // and moving (the Iaijutsu has a cast, the next instant was Gyofu), the no-target auto-target press (always Gyofu), and a
    // Gyofu queued before Meikyo's status showed. Replay over 48 pulls: 44 stacks on Gyofu -> 0, potency +0.2%.
    {
        var malTxt = File.ReadAllText(args[2]); var simpleTxt = File.ReadAllText(args[1]);
        int Pos(string t, string name) => t.IndexOf($"\"name\": \"{name}\"", StringComparison.Ordinal);
        E2E("SAM_Lv100_SlowMAL: no Gyofu under Meikyo: the status counts from the press, every Sen held and moving waits then Enpi, the no-target press is a finisher",
            malTxt.Contains("\"meikyo\": \"buff(MeikyoShisui) || justUsed(MeikyoShisui, 1.2)\"") && malTxt.Contains("\"meikyoFull\": \"meikyo && sen == 3\"")
            && malTxt.Contains("\"optMeikyoMoveWait\": \"1.5\"") && malTxt.Contains("\"optMeikyoMoveWait\": { \"label\"")
            && malTxt.Contains("\"when\": \"meikyoFull && !kaeshiHeld && inCombat && hasTarget && moving && movingTime < optMeikyoMoveWait && inRange(MidareSetsugekka)\"")
            && malTxt.Contains("{ \"name\": \"Enpi (Meikyo with every Sen held: takes no stack)\", \"action\": \"Enpi\", \"when\": \"meikyoFull && inCombat && hasTarget\" }")
            && Pos(malTxt, "Midare / Tendo Setsugekka") < Pos(malTxt, "Meikyo with every Sen held, moving: wait for the cast")
            && Pos(malTxt, "Enpi (out of melee)") < Pos(malTxt, "Enpi (Meikyo with every Sen held: takes no stack)") && Pos(malTxt, "Enpi (Meikyo with every Sen held: takes no stack)") < Pos(malTxt, "Meikyo Kasha")
            && malTxt.Contains("\"when\": \"optAutoTarget && autoTarget && !meikyo\"") && malTxt.Contains("\"when\": \"optAutoTarget && autoTarget && meikyo && !gauge(HasKa)\"")
            && malTxt.Contains("\"when\": \"optAutoTarget && autoTarget && meikyoFull && !kaeshiHeld && !moving\"")
            && Pos(malTxt, "Meikyo Kasha (no target: the game's auto-target picks one)") < Pos(malTxt, "Gyofu (no target: the game's auto-target picks one)"));
        // 2026-12-21 (user: "implement a similar mechanism [to the Ninja's] by which Gekko or Kasha is dynamically chosen based on
        // position assuming neither sen is registered, assuming Getsu and/or Ka don't need to be refreshed"). Replay over 48 pulls:
        // Gekko / Kasha missed 511 -> 442 (under Meikyo 105 -> 65, in combos 406 -> 377), True North 13.7 -> 13.5 per 10 min.
        E2E("SAM_Lv100_SlowMAL: with neither Getsu nor Ka held and both buffs safe, Gekko behind the target and Kasha at its flank (optSenByPosition, on); True North (Meikyo) follows what Meikyo presses next",
            malTxt.Contains("\"optSenByPosition\": \"1\"") && malTxt.Contains("\"optSenByPosition\": { \"label\"")
            && malTxt.Contains("\"senFree\": \"optSenByPosition && needsPositionals && !buff(TrueNorth) && !gauge(HasGetsu) && !gauge(HasKa) && buffTime(Fugetsu) > 4 * gcd && buffTime(Fuka) > 4 * gcd\"")
            && malTxt.Contains("\"byRear\": \"senFree && rear\"") && malTxt.Contains("\"byFlank\": \"senFree && flank\"")
            && malTxt.Contains("\"meikyoGekkoNext\": \"!gauge(HasGetsu) && (gauge(HasKa) || byRear || sen == 0 && banaDueNow && !byFlank)\"")
            && malTxt.Contains("\"meikyoKashaNext\": \"!gauge(HasKa) && !meikyoGekkoNext\"")
            && malTxt.Contains("\"when\": \"optTrueNorth && meikyo && wrongSide && !buff(TrueNorth)\"") && malTxt.Contains("\"gekkoNext\": \"if(meikyo, meikyoGekkoNext, combo(Jinpu))\"")
            && malTxt.Contains("{ \"name\": \"Meikyo Gekko (standing behind, neither Getsu nor Ka held)\", \"action\": \"Gekko\", \"when\": \"meikyo && byRear\" }")
            && malTxt.Contains("\"when\": \"meikyo && sen == 0 && banaDueNow && !byFlank\"")
            && malTxt.Contains("{ \"name\": \"Shifu (standing at the flank, neither Getsu nor Ka held)\", \"action\": \"Shifu\", \"when\": \"afterStarter && byFlank\" }")
            && Pos(malTxt, "Meikyo Gekko (standing behind, neither Getsu nor Ka held)") < Pos(malTxt, "Meikyo Kasha")
            && Pos(malTxt, "Meikyo Gekko (before Meikyo runs out; standing behind, neither Getsu nor Ka held)") < Pos(malTxt, "Meikyo Kasha (before Meikyo runs out)")
            && Pos(malTxt, "Shifu (Fuka would run out)") < Pos(malTxt, "Shifu (standing at the flank, neither Getsu nor Ka held)")
            && Pos(malTxt, "Shifu (standing at the flank, neither Getsu nor Ka held)") < Pos(malTxt, "Jinpu\", \"action\": \"Jinpu\", \"when\": \"afterStarter && !gauge(HasGetsu)"));
        E2E("SAM_Simple: no Gyofu under Meikyo either",
            simpleTxt.Contains("\"meikyoNow\": \"buff(MeikyoShisui) || justUsed(MeikyoShisui, 1.2)\"") && simpleTxt.Contains("\"meikyoFull\": \"meikyoNow && sen == 3\"")
            && simpleTxt.Contains("\"when\": \"optAutoTarget && autoTarget && !meikyoNow\"") && simpleTxt.Contains("\"when\": \"meikyoNow && !gauge(HasGetsu)\"")
            && simpleTxt.Contains("\"when\": \"meikyoFull && inCombat && hasTarget\"")
            && Pos(simpleTxt, "Enpi (Meikyo with every Sen held: takes no stack)") < Pos(simpleTxt, "Meikyo Gekko") && Pos(simpleTxt, "Meikyo Gekko") < Pos(simpleTxt, "Combo starter"));
    }
}

var malPath = args[2];
var mal = Load(File.ReadAllText(malPath), malPath);
E2E("SAM_Lv100_SlowMAL.json compiles", Errors(mal).Count == 0, string.Join(" | ", Errors(mal)));
var malSet = mal.GetType().GetProperty("Set")!.GetValue(mal);
if (malSet is not null)
{
    E2E("set-level when kept", Prop<string>(malSet, "WhenSource") == "level >= 100");
    var malRules = ((IEnumerable)malSet.GetType().GetProperty("Rules")!.GetValue(malSet)!).Cast<object>().ToList();
    var wait = malRules.First(r => Prop<string>(r, "Name") == "Wait for the pull");
    E2E("Wait is Wrath's Cease", Prop<uint>(wait, "ActionId") == 1_000_004);
    // 2026-11-26 (user: "There should be a rule that saves a True North charge for Meikyo and back to back Meikyo situations
    // should only occur once every 6 rotations"): Meikyo's True North first among the oGCDs after the Meikyo presses (any
    // charge); a combo's only when the next Meikyo keeps 1 charge, 2 before the 6th-minute double Meikyo.
    var malDefs = ((IEnumerable)malSet.GetType().GetProperty("Defines")!.GetValue(malSet)!).Cast<object>()
        .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
    var tnM = malRules.First(r => Prop<string>(r, "Name") == "True North (Meikyo)");
    var tnC = malRules.First(r => Prop<string>(r, "Name") == "True North");
    int Ix(string n) => malRules.FindIndex(r => Prop<string>(r, "Name") == n);
    // 2026-12-28 (user: "remove the rule to save True North charges for Meikyo and instead use them when Gekko or Kasha would
    // be executed out of position. Refer to NIN_ST.json"): the reserve (optTnForMeikyo, tnNeed, tnAfter, tnComboOk, meikyoIn)
    // is gone; both True North rules go by wrongSide, with any charge. Replay over 48 pulls: Gekko / Kasha missed 442 -> 449
    // (in combos 377 -> 192, under Meikyo 65 -> 257), True North 13.5 -> 14.9 per 10 min, potency -0.1%.
    E2E("SAM_Lv100_SlowMAL: True North when Gekko or Kasha is next and out of position (optTrueNorth, on), any charge, no reserve for Meikyo; Meikyo's before Senei",
        malDefs["optTrueNorth"] == "1"
        && new[] { "optTnForMeikyo", "tnNeed", "tnAfter", "tnComboOk", "meikyoIn" }.All(d => !malDefs.ContainsKey(d))
        && malDefs["gekkoNext"] == "if(meikyo, meikyoGekkoNext, combo(Jinpu))" && malDefs["kashaNext"] == "if(meikyo, meikyoKashaNext, combo(Shifu))"
        && malDefs["wrongSide"] == "needsPositionals && (gekkoNext && !rear || kashaNext && !flank)"
        && Prop<uint>(tnM, "ActionId") == 7546 && Prop<bool>(tnM, "Weave") && Prop<string>(tnM, "WhenSource") == "optTrueNorth && meikyo && wrongSide && !buff(TrueNorth)"
        && Prop<uint>(tnC, "ActionId") == 7546 && Prop<bool>(tnC, "Weave") && Prop<string>(tnC, "WhenSource") == "optTrueNorth && !meikyo && wrongSide && !buff(TrueNorth)"
        && Prop<string>(malRules.First(r => Prop<string>(r, "Name") == "Pre-pull True North"), "WhenSource").StartsWith("optTrueNorth && !inCombat")
        && Ix("True North (Meikyo)") < Ix("Senei") && Ix("True North (Meikyo)") > Ix("Spare Meikyo") && Ix("True North") > Ix("Shinten"),
        malDefs["wrongSide"]);
    // 2026-11-27 (user: "fix the samurai rotation at the beginning of p3, it's using Meikyo charges on kasha and gekko when I
    // already have the sen"): Meikyo's finishers only for a missing Sen (not for Fugetsu/Fuka with the Sen held); Midare /
    // Tendo at 3 Sen under Meikyo with the buffs down; Higanbana under Meikyo with Fugetsu once the Tendo is spent.
    string MSrc(string n) => Prop<string>(malRules.First(r => Prop<string>(r, "Name") == n), "WhenSource");
    E2E("SAM_Lv100_SlowMAL: Meikyo stacks only on missing Sen; Tendo at 3 Sen under Meikyo with the buffs down; Higanbana under Meikyo needs Fugetsu after the Tendo",
        MSrc("Meikyo Kasha") == "meikyo && !gauge(HasKa)" && MSrc("Meikyo Gekko") == "meikyo && !gauge(HasGetsu)" && MSrc("Meikyo Yukikaze") == "meikyo && !gauge(HasSetsu)"
        && malRules.Where(r => Prop<string>(r, "Name").StartsWith("Meikyo ") && Prop<uint>(r, "ActionId") is 7481 or 7482 or 7480).All(r => !Prop<string>(r, "WhenSource").Contains("!buff(Fu"))
        && MSrc("Midare / Tendo Setsugekka").Contains("(buffsUp || meikyo)") && MSrc("Higanbana").Contains("(buffsUp || meikyo && !tendo && buff(Fugetsu))")
        // and no second Meikyo right after one at a phase's start (back-to-back Meikyos are the 6th-minute reset's)
        && MSrc("Meikyo after downtime").EndsWith("&& chargeForRaid && !recentBurst"));
    // 2026-12-13 (user: an audit against the five top FFLogs Samurai of Dancing Mad, "compare against my logs", "Fix it";
    // scripts/sam_compare.py). A target that leaves on a timer (Phase 2's enrage check 44 s after Light of Judgment #3,
    // Phase 4's end 5 s into Ultima Upsurge #2, the kill): Ogi and Kaeshi Namikiri, Zanshin and a held Kaeshi go at once
    // and no Higanbana is started (live, Phase 2's last Ogi was lost in 30% of the user's pulls, its Kaeshi in 67%). A
    // spare Meikyo whenever a charge is back in time for the next burst. Meditate with no target, its channel left alone.
    // No Meikyo with nothing targeted.
    {
        double Leaving(string def, int casts, double since, double ct = 0, double hp = 50) => Eval(def, new()
        {
            [def] = malDefs[def].Replace("castsSeen(LightOfJudgment)", "n").Replace("sinceCast(LightOfJudgment)", "t").Replace("castsSeen(UltimaUpsurge)", "n").Replace("sinceCast(UltimaUpsurge)", "t")
                .Replace("combatTime", "ct").Replace("targetHp", "hp"),
            ["zone"] = "1363", ["boss"] = "1", ["n"] = $"{casts}", ["t"] = $"{since}", ["ct"] = $"{ct}", ["hp"] = $"{hp}"
        });
        var meikyoRules = new[] { "Meikyo after downtime", "Raid burst Meikyo (deadline)", "Meikyo for Higanbana", "Burst Meikyo", "Meikyo (end of the fight)", "Spare Meikyo" };
        var med = malRules.First(r => Prop<string>(r, "Name") == "Meditate (no target)");
        var medWait = malRules.First(r => Prop<string>(r, "Name").StartsWith("Meditate (channelling"));
        E2E("SAM_Lv100_SlowMAL: a target about to leave (Phase 2, Phase 4, the kill): Ogi, Kaeshi Namikiri, Zanshin and a held Kaeshi go, no Higanbana; spare Meikyo; Meditate with no target; no Meikyo without a target",
            Leaving("p2Ending", 3, 21) == 1 && Leaving("p2Ending", 3, 20) == 0 && Leaving("p2Ending", 3, 46) == 0 && Leaving("p2Ending", 2, 30) == 0
            && Leaving("p4Ending", 1, 15) == 1 && Leaving("p4Ending", 1, 14) == 0 && Leaving("p4Ending", 2, 5.9) == 1 && Leaving("p4Ending", 2, 6) == 0
            && Leaving("p5Ending", 0, 0, ct: 1080, hp: 19) == 1 && Leaving("p5Ending", 0, 0, ct: 1080, hp: 20) == 0 && Leaving("p5Ending", 0, 0, ct: 600, hp: 5) == 0
            && malDefs["targetLeaving"] == "p2Ending || p4Ending || p5Ending" && malDefs["banaDueNow"].StartsWith("!p1Ending && !targetLeaving && ")
            && new[] { "Higanbana", "Higanbana (realign)", "Yukikaze (for Higanbana)" }.All(n => MSrc(n).Contains("!p1Ending && !targetLeaving"))
            && new[] { "Ogi Namikiri (before Ogi Namikiri Ready runs out)", "Ogi Namikiri / Kaeshi", "Zanshin", "Kaeshi Setsugekka" }.All(n => MSrc(n).Contains("|| targetLeaving"))
            && MSrc("Kaeshi Namikiri (target about to leave)") == "targetLeaving && hook(OgiNamikiri) == id(KaeshiNamikiri) && inRange(OgiNamikiri)"
            && MSrc("Shinten").Contains("|| p5Ending)")
            && malDefs["meikyoSpare"] == "charges(MeikyoShisui) >= 1 && !raidBurstDue && chargeCd(MeikyoShisui) <= min(banaLeft - 9, nextRaidIn - 25)"
            && meikyoRules.All(n => MSrc(n).Contains("hasTarget")) && malDefs["meikyoAt3Sen"].StartsWith("hasTarget && ")
            && Prop<uint>(med, "ActionId") == 7497 && !Prop<bool>(med, "Weave") && Prop<string>(med, "WhenSource").StartsWith("optMeditate && inCombat && !hasTarget && !moving && stoodStill >= 1 ")
            && Prop<string>(medWait, "WhenSource") == "optMeditate && buff(Meditate) && !hasTarget" && malRules.IndexOf(medWait) == malRules.IndexOf(med) - 1
            && malDefs["optMeditate"] == "1" && 20 + 2.14 * 3 < 44 && 5.0 < 6);
    }
}

var symbolsType = wrath.GetType("WrathCombo.CustomRules.JobRuleSymbols", true)!;
var samSymbols = symbolsType.GetMethod("For")!.Invoke(null, ["SAM"])!;
var gaugeFields = Prop<IReadOnlyList<string>>(samSymbols, "GaugeFields");
E2E("SAM gauge fields", gaugeFields.Contains("Kenki") && gaugeFields.Contains("HasGetsu"), string.Join(", ", gaugeFields));

void ExpectError(string name, string json, string expected)
{
    var errs = Errors(Load(json, $"{name}.json"));
    E2E(name, errs.Any(e => e.Contains(expected, StringComparison.OrdinalIgnoreCase)), $"-> {string.Join(" | ", errs)}");
}

ExpectError("bad json", "{ \"job\": \"SAM\", ", "JSON:");
ExpectError("unknown job", "{ \"job\": \"XYZ\", \"replaces\": [\"Hakaze\"] }", "unknown job 'XYZ'");
ExpectError("class maps to job", "{ \"job\": \"LNC\", \"replaces\": [\"Senei\"] }", "unknown action 'Senei'");
ExpectError("gauge typo", "{ \"job\": \"SAM\", \"replaces\": [\"Hakaze\"], \"rules\": [ { \"action\": \"Shinten\", \"when\": \"gauge(Kenkii) > 50\" } ] }", "not a gauge field");
ExpectError("status typo", "{ \"job\": \"SAM\", \"replaces\": [\"Hakaze\"], \"rules\": [ { \"action\": \"Shinten\", \"when\": \"buff(Tendoo)\" } ] }", "Unknown status 'Tendoo'");
ExpectError("no replaces (no game data for a default)", "{ \"job\": \"SAM\", \"rules\": [] }", "single-target combo starter");

var drg = Load("{ \"job\": \"lnc\", \"replaces\": [\"TrueThrust\"], \"rules\": [ { \"action\": \"LanceCharge\", \"weave\": true } ] }", "drg.json");
E2E("class name normalised (LNC -> DRG)", Errors(drg).Count == 0 && Prop<object>(drg, "Job").ToString() == "DRG", string.Join(" | ", Errors(drg)));

E2E("example embedded", wrath.GetManifestResourceNames().Contains("WrathCombo.CustomRules.Examples.SAM_Simple.json") && wrath.GetManifestResourceNames().Contains("WrathCombo.CustomRules.Examples.SAM_Lv100_SlowMAL.json"), string.Join(", ", wrath.GetManifestResourceNames().Where(n => n.Contains("CustomRules"))));
// ---- The per-job "Custom Rules - Single Target" mode ----
var presetType = wrath.GetType("WrathCombo.Combos.Preset", true)!;
CustomAttributeData? Attr(string preset, string attrName) =>
    presetType.GetField(preset)!.GetCustomAttributesData().FirstOrDefault(a => a.AttributeType.Name == attrName);
int Order(string preset) => (int)Attr(preset, "JobInfoAttribute")!.ConstructorArguments.Last().Value!;
IEnumerable<string> Conflicts(string preset) =>
    ((IEnumerable<CustomAttributeTypedArgument>)Attr(preset, "ConflictingCombosAttribute")!.ConstructorArguments[0].Value!)
    .Select(a => Enum.GetName(presetType, a.Value!)!);

E2E("SAM_ST_CustomRules = 15030", (int)Enum.Parse(presetType, "SAM_ST_CustomRules") == 15030);
E2E("marked [CustomRulesCombo]", Attr("SAM_ST_CustomRules", "CustomRulesCombo") is not null);
var replaceArgs = ((IEnumerable<CustomAttributeTypedArgument>)Attr("SAM_ST_CustomRules", "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
E2E("replaces Hakaze + Gyofu (same as Simple/Advanced)", replaceArgs.SequenceEqual([7477u, 36963u]));
var autoArgs = Attr("SAM_ST_CustomRules", "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).ToList();
E2E("AutoAction(single target, not heal) -> Single Target DPS custom action + Auto-Mode", autoArgs.SequenceEqual([false, false]));
E2E("UI order: Simple AoE < Custom Rules < Advanced ST",
    Order("SAM_AoE_SimpleMode") < Order("SAM_ST_CustomRules") && Order("SAM_ST_CustomRules") < Order("SAM_ST_AdvancedMode"),
    $"({Order("SAM_ST_SimpleMode")}, {Order("SAM_AoE_SimpleMode")}, {Order("SAM_ST_CustomRules")}, {Order("SAM_ST_AdvancedMode")})");
// Custom Rules runs in front of Simple/Advanced (higher preset value = evaluated first) and falls through, so no conflicts.
E2E("no conflicts on Custom Rules", Attr("SAM_ST_CustomRules", "ConflictingCombosAttribute") is null);
E2E("Simple/Advanced don't conflict with Custom Rules", !Conflicts("SAM_ST_SimpleMode").Contains("SAM_ST_CustomRules") && !Conflicts("SAM_ST_AdvancedMode").Contains("SAM_ST_CustomRules"));
E2E("Custom Rules evaluated before Simple/Advanced (higher preset value)", (int)Enum.Parse(presetType, "SAM_ST_CustomRules") > (int)Enum.Parse(presetType, "SAM_ST_AdvancedMode"));
E2E("old global preset removed", !Enum.GetNames(presetType).Contains("Custom_RuleRotation"));
var comboClass = wrath.GetType("WrathCombo.CustomRules.SAM_ST_CustomRules");
E2E("combo class found by ActionReplacer (direct CustomCombo subclass)", comboClass?.BaseType?.Name == "CustomCombo");
E2E("settings field CustomRuleSelections", wrath.GetType("WrathCombo.Core.Configuration")!.GetField("CustomRuleSelections") is not null);
E2E("settings field CustomRuleOptions", wrath.GetType("WrathCombo.Core.Configuration")!.GetField("CustomRuleOptions") is not null);

// ---- Rule set options ("opt..." defines) set from the settings ----
{
    var withOptions = engine.GetMethod("CompileWithOptions", BindingFlags.NonPublic | BindingFlags.Static)!;
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    var planPath = Path.Combine(examples, "DMU_Mit_SAM.json");
    var planText = File.ReadAllText(planPath);
    object Opt(object loaded, string name) => ((IEnumerable)Prop<object>(loaded, "Options")).Cast<object>().First(o => Prop<string>(o, "Name") == name);
    var plain = Load(planText, planPath);
    var slot = Opt(plain, "optMeleeSlot");
    // 0 = Auto (the BossMod party role) since 2026-11-30, a third choice.
    E2E("option from the file: optMeleeSlot = 0 (Auto), labelled, 3 choices",
        Prop<string>(slot, "Value") == "0" && Prop<string>(slot, "FileValue") == "0" && Prop<string>(slot, "Label") == "Melee slot"
        && ((IEnumerable)Prop<object>(slot, "Choices")).Cast<object>().Count() == 3);
    var set2 = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optMeleeSlot"] = "2" }])!;
    var slot2 = Opt(set2, "optMeleeSlot");
    E2E("option set in the settings replaces the file's value", Prop<string>(slot2, "Value") == "2" && Prop<string>(slot2, "FileValue") == "0" && Errors(set2).Count == 0);
    // Every bundled option has an entry now, so a file of its own for the fallback.
    const string bareText = "{ \"name\": \"bare\", \"job\": \"SGE\", \"replaces\": [\"Dosis\"],\n  \"define\": {\n    // 1 keeps the tank shield to moments you are moving.\n    \"optTankShieldOnlyMoving\": \"1\"\n  },\n  \"rules\": [ { \"name\": \"x\", \"action\": \"Dosis\", \"when\": \"optTankShieldOnlyMoving\" } ] }";
    var moving = Opt(Load(bareText, "bare.json"), "optTankShieldOnlyMoving");
    E2E("option without an entry: label from its name, help from the comment above",
        Prop<string>(moving, "Label") == "Tank shield only moving" && Prop<string>(moving, "Help").Contains("moving") && Prop<object?>(moving, "Choices") is null,
        $"({Prop<string>(moving, "Label")})");
}
// ---- Statuses the environment applies: buff() only sees statuses you applied ----
{
    // Accretion (1604), Earth Resistance Down II (3372) and Primordial Crust (5454) come from the environment (source E0000000),
    // so buff(id) is false even while you have one; buffAny(id) sees them. With buff(1604) the Sage plan healed the other
    // healer while the Sage's own Accretion ran out (2026-11-02 18:30, a wipe at Black Hole).
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    var envBuff = new System.Text.RegularExpressions.Regex(@"(?<![A-Za-z])buff\((1604|3372|5454)\)");
    var hits = Directory.GetFiles(examples, "*.json").Where(f => envBuff.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();
    E2E("no rule file tests an environment status (Accretion, Earth Resistance Down II, Primordial Crust) with buff()", hits.Count == 0, string.Join(", ", hits));
    // Sage: Krasis takes a press before the Accretion heal, so only with 3.4 s of the Accretion left, and on you only under 70%.
    var sgePlan = File.ReadAllText(Path.Combine(examples, "DMU_Mit_SGE.json"));
    // Phase 2's start (2026-11-14, user: shield both tanks while Kefka is away, Haima on the main tank and Taurochole on the off
    // tank, then Eukrasia for Eukrasian Dosis on his return; aggro resets there, so not by the boss's target): the off tank is
    // Revolting Ruin III #2's cast target, the main tank the one without that Taurochole; timed from the third Mystery Magic
    // (+23.8 s: both still up at the first Ultimate Embrace's hit, +38.9 s); Taurochole kept for it from 160 s; the first
    // Ultimate Embrace left out of the boss's-target buster rules. 2026-11-15, user, in this order: Eukrasian Diagnosis on both
    // tanks while Kefka is away (until he is back), Eukrasian Dosis on his return, Haima on the main tank
    // (tank !castTarget(RevoltingRuinIII)), Taurochole on the off tank.
    {
        var sgeSt = File.ReadAllText(Path.Combine(examples, "SGE_ST_DPS.json"));
        var p2 = new[] { "Phase 2 start: Eukrasia for the tank shields", "Phase 2 start: Eukrasian Diagnosis on a tank",
            "Phase 2 start: Eukrasia for Eukrasian Dosis on Kefka's return", "Phase 2 start: Eukrasian Dosis on Kefka's return",
            "Phase 2 start: Haima on the main tank (not Revolting Ruin III #2's)", "Phase 2 start: Taurochole on the off tank (Revolting Ruin III #2's)",
            "Phase 2 start: Rhizomata for that Taurochole", "Phase 2 start: hold the Eukrasia for Kefka" };
        var idx = p2.Select(n => sgeSt.IndexOf("\"name\": \"" + n + "\"")).ToList();
        string RuleText(string n) { var i = sgeSt.IndexOf("\"name\": \"" + n + "\""); return i < 0 ? "" : sgeSt.Substring(i, sgeSt.IndexOf('}', i) - i); }
        E2E("SGE_ST_DPS: Phase 2's start shields both tanks, then Eukrasian Dosis on Kefka, Haima on the main tank, Taurochole on Revolting Ruin III #2's tank",
            idx.All(i => i > 0) && idx.SequenceEqual(idx.OrderBy(i => i)) && idx[0] < sgeSt.IndexOf("\"name\": \"Kardia on the boss's target\"")
            && RuleText(p2[5]).Contains("\"target\": \"ot !Kerachole !82 !409 !810 !811 !3255 !1836, castTarget(RevoltingRuinIII) !Kerachole") && RuleText(p2[5]).Contains("ue1HaimaDone && gall >= 1 && !tankHas(2619)")
            && RuleText(p2[4]).Contains("\"target\": \"mt !Haima !Panhaima !82 !409 !810 !811 !3255 !1836, tank !castTarget(RevoltingRuinIII) !Haima !Panhaima")
            && RuleText(p2[0]).Contains("\"when\": \"p2Gap && !hasTarget && !euk && tanksUnshielded >= 1\"")
            && sgeSt.Contains("\"p2Gap\": \"planZone && castsSeen(MysteryMagic) >= 3 && castsSeen(UltimateEmbrace) == 0 && sinceCast(MysteryMagic) >= 16.0\"")
            && sgeSt.Contains("castsSeen(UltimateEmbrace) == 0 && sinceCast(MysteryMagic) >= 26.0 && (dot || debuff(EukrasianDyskrasia) || justUsed(EukrasianDosis3, 3) || sinceCast(MysteryMagic) >= 31.0) || castsSeen(UltimateEmbrace) == 1 && ueBoth")
            && sgeSt.Contains("|| ueBoth && castsSeen(UltimateEmbrace) >= 2)) && !busterRuin")
            && System.Text.RegularExpressions.Regex.Matches(sgeSt, "\"action\": \"Taurochole\"[^}]*!ue1TauroKeep").Count == 4,
            string.Join(" ", idx));
    }
    // Earthquake (2026-11-16, user: "Make the change"): Ixochole as everyone drops to 1 HP (Rhizomata first if needed), under
    // the sheet's Zoe'd Eukrasian Prognosis II from The Decisive Battle (nothing hits the party in between; Earthquake deals no
    // damage), ahead of the tanks' heals, never filling a holder; from the end of the ninth Ultima Blaster's shield window to
    // Earthquake, Ixochole is kept and no party shield goes out that would keep the Zoe'd one off (both files).
    {
        string Rule(string n) { var i = sgePlan.IndexOf("\"name\": \"" + n + "\""); return i < 0 ? "" : sgePlan.Substring(i, sgePlan.IndexOf('}', i) - i); }
        int At(string n) => sgePlan.IndexOf("\"name\": \"" + n + "\"");
        var sgeSt2 = File.ReadAllText(Path.Combine(examples, "SGE_ST_DPS.json"));
        var prep = "\"eqPrep\": \"zone == 1363 && castsSeen(VacuumWave) == 1 && castsSeen(Earthquake) == 0 && sinceCast(VacuumWave) >= 22.1\"";
        E2E("DMU_Mit_SGE: Ixochole at Earthquake's drop to 1 HP, ahead of the tanks' heals; Ixochole and party shields held from the ninth Ultima Blaster",
            sgePlan.Contains("\"optEqIxochole\": \"1\"") && !sgePlan.Contains("Pepsis")
            && sgePlan.Contains("sinceCast(Earthquake) >= 7.2 && sinceCast(Earthquake) < 12 && accretion && accNoFill && !justUsed(Ixochole, 5)")
            && Rule("Earthquake: Ixochole at the drop").Contains("\"when\": \"eqIxo && gall >= 1\"")
            && Rule("Earthquake: Rhizomata for that Ixochole").Contains("eqIxo && gall == 0 && ready(Ixochole)")
            && At("Earthquake: Diagnosis on the DPS's Accretion") < At("Earthquake: Ixochole at the drop")
            && At("Earthquake: Rhizomata for that Ixochole") < At("Earthquake: Taurochole on a tank under the Crust line")
            && sgePlan.Contains(prep) && sgePlan.Contains("tankHp >= 50 && !eqPrep))")
            && sgeSt2.Contains(prep) && sgeSt2.Contains("progShieldsDown && !eqHold && !eqPrep")
            && sgeSt2.Contains("partyAvgHp < optIxocholeHp && !eqHold && !eqPrep") && sgeSt2.Contains("partyBelow(optIxocholeHp) >= min(3, partyAlive - 1) && !eqHold && !eqPrep"));
    }
    // The third Trap (2026-11-17, user: "Do it"): no Eukrasia held for it; its shield window in two parts, before the Trap
    // (Graven Image #3 + 3.0-4.8 s) and after it (+7.8-12), so the GCD keeps going through the Trap.
    E2E("DMU_Mit_SGE: the third Trap's shield before it and after it, no Eukrasia held through it",
        sgePlan.Contains("\"dtt3Shield\": \"castsSeen(GravenImage) == 3 && (sinceCast(GravenImage) >= 3 && sinceCast(GravenImage) < 4.8 || sinceCast(GravenImage) >= 7.8 && sinceCast(GravenImage) < 12)\"")
        && sgePlan.Contains("\"leanPre\": \"dtt1Pre || dtt2Pre\"") && sgePlan.Contains("\"shieldPre\": \"optLeanShields == 0 && leanPre || ub9Pre ||")
        && !System.Text.RegularExpressions.Regex.Match(sgePlan, "\"shieldPre\": \"[^\"]*\"").Value.Contains("dtt3Pre"));
    // Lean shields (2026-11-18, user: "do it"): off by default; with it, the planned shields whose hits killed nobody more in the
    // party HP replay go (the first Mystery Magic, the first two Traps, both Gravitas, the second Mystery Magic, the first Forsaken,
    // with their Zoes and pre-hit shields); Wave Cannon's, every Light of Judgment's, the third Trap's, the towers' and everything
    // from Phase 3 on stay.
    // Balanced (2026-11-24, user: "Find me a balanced SGE that doesn't leave everyone exposed <25% hp while optimizing DPS"): a
    // third choice, the default, keeping both Mystery Magics' shields (and the first one's Zoe) and dropping the other five.
    E2E("DMU_Mit_SGE: planned shields full / balanced (default: keeps both Mystery Magics') / lean",
        sgePlan.Contains("\"optLeanShields\": \"2\"") && sgePlan.Contains("\"optLeanShields\": { \"label\": ")
        && sgePlan.Contains("\"choices\": { \"0\": \"Full: every planned shield\", \"2\": \"Balanced: skip five, keep both Mystery Magics'\", \"1\": \"Lean: skip all seven (most DPS)\" }")
        && sgePlan.Contains("\"leanMm\": \"mm1Early || mm1 || mm2Shield\"") && sgePlan.Contains("\"leanMmZoe\": \"zoe1\"")
        && sgePlan.Contains("\"leanShields\": \"mm1Early || mm1 || dtt1Shield || gravitas1 || gravitas2Shield || dtt2Shield || mm2Shield || forsaken1Shield\"")
        && sgePlan.Contains("\"leanZoe\": \"zoe1 || dtt2Late || forsaken1Shield\"")
        && sgePlan.Contains("\"shieldsWhen\": \"optLeanShields == 0 && leanShields || optLeanShields == 2 && leanMm || waveCannonShield || loj1Shield || loj2Shield || dtt3Shield || towers1Shield")
        && sgePlan.Contains("\"zoeWhen\": \"optLeanShields == 0 && leanZoe || optLeanShields == 2 && leanMmZoe || loj3Shield"));
    // The capping Druochole waits for the plan's first Light of Judgment Kerachole while Kerachole will be back for it (2026-11-18,
    // user: "do it"; scripts/sge_gall_burns.py: burns with a real Addersgall use within 2 s 11 -> 2 of about 1,040 in 400 pulls).
    {
        var st2 = File.ReadAllText(Path.Combine(examples, "SGE_ST_DPS.json"));
        E2E("SGE_ST_DPS: the capping Druochole waits for the plan's first Light of Judgment Kerachole",
            st2.Contains("\"keraPlanSoon\": \"planZone && castsSeen(LightOfJudgment) == 1 && enemyCast(LightOfJudgment) && enemyCastIn(LightOfJudgment) >= 2.5 && cd(Kerachole) < enemyCastIn(LightOfJudgment) - 2.0\"")
            && st2.Contains("\"when\": \"inCombat && gallCapping && !eqHold && !keraPlanSoon\""));
    }
    E2E("DMU_Mit_SGE: Accretion Krasis only with time left for the heal",
        sgePlan.Contains("\"accKrasisH\": \"sinceCast(Earthquake) < 18.0 && (!buffAny(1604) || playerHp < 70)\"")
        && sgePlan.Contains("\"accKrasisO\": \"sinceCast(Earthquake) < 18.0\"")
        && System.Text.RegularExpressions.Regex.Matches(sgePlan, "\"action\": \"Krasis\"[^}]*accKrasis[HO]").Count == 2
        && System.Text.RegularExpressions.Regex.Matches(sgePlan, "\"name\": \"Earthquake: Krasis on the (healer's|DPS's) Accretion").Count == 2);
    // Phase 3 Earthquake (2026-11-11, the user: "heal the accretion from the highest line order player, ensure that no one has
    // the earth crystal vulnerability then heal other accretion while keeping the tanks alive"; 2026-11-17, the user: "the
    // accretion heal order is Healer -> DPS" and "primarily executed by the WHM/AST instead of the SGE/SCH": the guides, and
    // 24 of 25 top clears and 36 of 38 of the user's Earthquakes, whatever the line): the three healer plans take the
    // Accretions one at a time, the healer's (you or the other healer) first, then the DPS's (tanks never get one),
    // each only with nothing still to pulse (no Earth Resistance Down II, no Accretion off or Crust broken in 3.2 s), the party
    // able to take the pulse and the tanks over the Crust line; a tank holding a Crust under that line gets
    // single-target heals; AoE heals never fill a holder. The Sage leaves them to a living White Mage or Astrologian (accMine)
    // but at the last call; the White Mage and Astrologian always take them.
    foreach (var (planFile, heals) in new[] { ("DMU_Mit_SGE.json", 4), ("DMU_Mit_WHM.json", 4), ("DMU_Mit_AST.json", 3) })
    {
        var plan = File.ReadAllText(Path.Combine(examples, planFile));
        var sage = planFile == "DMU_Mit_SGE.json";
        var rx = System.Text.RegularExpressions.Regex.Matches(plan, "[{] \"name\": \"Earthquake: [^\"]* on the (healer's|DPS's) Accretion\"[^}]*[}]").Select(m => m.Value).ToList();
        var first = rx.Where(r => r.Contains("on the healer's Accretion")).ToList();
        var second = rx.Where(r => r.Contains("on the DPS's Accretion")).ToList();
        var mine = sage ? "accMine && " : "";
        // The Astrologian's plan went through the Earthquake model (RuleSim AstEqModel, 2026-12-18, user: "just make sure the
        // accretions are removed before they expire without killing anyone"): its deadline is tied to Macrocosmos running out,
        // it won't take the healer's off while the other holder is nearly full, it heals the party from the hit, and its tank
        // lines are 70 / 60.
        var ast = planFile == "DMU_Mit_AST.json";
        // 2026-12-30: the Astrologian's and the White Mage's plans both went through the corrected model (the White Mage's as it
        // was: 7 of 40 clean) and share the reworked gate: two last calls, the nearly full holder first.
        var whm = planFile == "DMU_Mit_WHM.json";
        var reworked = ast || whm;
        E2E($"{planFile}: Accretions the healer's first, then the DPS's, one at a time, safe from the pulse",
            first.Count == heals && second.Count == heals
            && first.All(r => r.Contains("\"target\": \"self 1604, healer 1604\"") && r.Contains("\"when\": \"accDoH"))
            && second.All(r => r.Contains("\"target\": \"dps 1604\"") && r.Contains("\"when\": \"accDoO"))
            && plan.Contains("\"accHHp\": \"hpWithRole(healer, 1604)\"") && plan.Contains("\"accOHp\": \"hpWithRole(dps, 1604)\"")
            && plan.Contains("\"accQuiet\": \"partyWith(3372) == 0 && partyLost(1604) >= 3.2 && partyLost(5454) >= 3.2\"")
            && plan.Contains($"\"accGo\": \"accretion && accQuiet && (accPartySafe && accTanksSafe || {(ast ? "accSoft && accOthersSafe || accLate) && !macroTooLate" : whm ? "accSoft && accOthersSafe || accLate)" : "accLate)")}\"")
            && plan.Contains("\"accPartySafe\": \"partyBelowShielded(optAccSafeHp, 1604) == 0\"")
            && plan.Contains($"\"accDoH\": \"{mine}accGo && accHUp && (!accOUp || accLate || accOHp > optAccSafeHp{(reworked ? " && (accOHp < accFillLine || accHHp >= accFillLine)" : "")})\"")
            && plan.Contains($"\"accDoO\": \"{mine}accGo && accOUp && {(reworked ? "(!accHUp || !accLate && accOHp >= accFillLine && accHHp < accFillLine && accHHp > optAccSafeHp)" : "!accHUp")}\"")
            && plan.Contains($"\"accTopUp\": \"{(ast ? "(accretion || eqHurt)" : "accretion")} && !accLate && (!accPartySafe || accHUp && accOUp && accOHp <= optAccSafeHp)\"")
            && plan.Contains($"\"accNoFill\": \"(!accHUp || accHHp < {(ast ? 50 : whm ? 60 : 65)}) && (!accOUp || accOHp < {(ast ? 50 : whm ? 60 : 65)})\"")
            && plan.Contains("\"optAccSafeHp\": \"45\"") && plan.Contains($"\"optCrustTankHp\": \"{(ast ? 70 : 60)}\"")
            && plan.Contains($"\"optAccTankHp\": \"{(ast ? 60 : 45)}\"") && plan.Contains("\"accTanksSafe\": \"optAccTankHp <= 0 || tankHp >= optAccTankHp\"")
            && !plan.Contains("optAccFirstLine") && !plan.Contains("1604 3004") && !plan.Contains("1604 3005") && !plan.Contains("accDo1")
            && !plan.Contains("accFirst") && !plan.Contains("accSecond") && !plan.Contains("accPartyLow")
            && (sage ? plan.Contains("\"optAccLeave\": \"1\"") && plan.Contains("\"optAccLeave\": { \"label\": ")
                       && plan.Contains("\"regenOn\": \"coHealerAlive && partyJob(WHM) + partyJob(AST) >= 1\"")
                       && plan.Contains("\"accMine\": \"!optAccLeave || !regenOn || accLate\"")
                     : !plan.Contains("accMine") && !plan.Contains("optAccLeave")),
            $"{first.Count}/{second.Count}");
        var tankRules = System.Text.RegularExpressions.Regex.Matches(plan, "[{] \"name\": \"Earthquake: [^\"]* on a tank under the Crust line[^\"]*\"[^}]*[}]").Select(m => m.Value).ToList();
        E2E($"{planFile}: tanks kept over the Crust line, never on an Accretion holder",
            tankRules.Count >= 4 && tankRules.All(r => r.Contains("crustTank") && (!r.Contains("\"target\"") || r.Contains("\"target\": \"tank 5454")))
            && plan.Contains("\"crustTank\": \"zone == 1363 && optCrustTankHp > 0 && castsSeen(Earthquake) == 1 && sinceCast(Earthquake) >= 7 && tankHas(5454) && tankHp < optCrustTankHp\""),
            tankRules.Count.ToString());
        var topUp = System.Text.RegularExpressions.Regex.Matches(plan, "[{] \"name\": \"Earthquake: [^\"]* before an Accretion[^\"]*\"[^}]*[}]").Select(m => m.Value).ToList();
        E2E($"{planFile}: before an Accretion, a party heal only when it can't fill a holder; single heals on non-holders",
            topUp.Count >= 4 && topUp.All(r => r.Contains("accTopUp") && (r.Contains("\"target\": \"lowest !1604") || r.Contains("accNoFill"))),
            topUp.Count.ToString());
    }
    // The heal buttons hold an Accretion holder's heal while a pulse is still to come: after an Accretion or a broken Crust.
    var popped = new[] { "SGE_ST_Heal.json", "SGE_AoE_Heal.json", "WHM_AoE_Heal.json", "AST_ST_Heal.json", "AST_AoE_Heal.json" }
        .Where(f => !File.ReadAllText(Path.Combine(examples, f)).Contains("\"accretionPopped\": \"accretion && (partyLost(1604) < 3.2 || partyLost(5454) < 3.2)\"")).ToList();
    E2E("heal buttons: the Accretion hold covers a broken Primordial Crust too", popped.Count == 0, string.Join(", ", popped));
}

// ---- Astrologian cards: the party member under your mouse in the party list first ----
{
    // Play I uses `card` (Wrath's pick, with its Quick Target Cards override); Play II and III put `mouseover` first, with the
    // card's own status filter, so a hover sends the card there (2026-11-03, the user's request).
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    var bad = new List<string>();
    var plays = 0;
    foreach (var f in Directory.GetFiles(examples, "*.json").Where(f => Path.GetFileName(f) is var n && (n.StartsWith("AST_") || n == "DMU_Mit_AST.json")))
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "\\{ \"name\": \"([^\"]*)\", \"action\": \"(Play[123])\"[^}]*?\"target\": \"([^\"]*)\""))
        {
            plays++;
            var ok = m.Groups[2].Value == "Play1"
                ? m.Groups[3].Value.StartsWith("card")
                : System.Text.RegularExpressions.Regex.IsMatch(m.Groups[3].Value, "^mouseover [^,]*!(3888|3890|3891|3892)");
            if (!ok) bad.Add($"{Path.GetFileName(f)}: {m.Groups[1].Value}");
        }
    E2E("Astrologian cards: Play I on `card`, Play II and III on the hovered party member first", plays == 30 && bad.Count == 0,
        $"{plays} card rules; {string.Join("; ", bad)}");

    // Outside Dancing Mad the card cycle never stalls (the user, 2026-11-03: cards played by hand in dungeons; a draw waited
    // 64 s behind a Balance held 118 s for a Divination that trash kept holding). Truth table of the two defines, with the
    // builtins they read as plain values; and the rules that use them, in both DPS files.
    foreach (var f in new[] { "AST_ST_DPS.json", "AST_AoE_DPS.json" })
    {
        var t = File.ReadAllText(Path.Combine(examples, f));
        string Def(string n) => System.Text.RegularExpressions.Regex.Match(t, $"\"{n}\": \"([^\"]*)\"").Groups[1].Value;
        string Sub(string s) => s.Replace("cd(AstralDraw)", "cdDraw").Replace("cd(Divination)", "cdDiv");
        double PlayOne(int plan, int card, int divUp, double cdDraw, double cdDiv, int held) => Eval(Sub(Def("playOneNow")), new()
            { ["planZone"] = $"{plan}", ["card1"] = $"{card}", ["divUp"] = $"{divUp}", ["cdDraw"] = $"{cdDraw}", ["cdDiv"] = $"{cdDiv}", ["holdDiv"] = $"{held}" });
        double AtOnce(int opt, int plan, int bossEnc) => Eval(Def("cardsAtOnce"), new() { ["optCardsOnTrash"] = $"{opt}", ["planZone"] = $"{plan}", ["bossEncounter"] = $"{bossEnc}" });
        E2E($"{f}: outside Dancing Mad the Play I card goes before the next draw when Divination is over 10 s off or held; utility cards at once on trash",
            PlayOne(0, 1, 0, 1, 30, 0) == 1 && PlayOne(0, 1, 0, 1, 5, 0) == 0 && PlayOne(0, 1, 0, 1, 0, 1) == 1 && PlayOne(1, 1, 0, 1, 30, 0) == 0
            && PlayOne(0, 1, 1, 1, 100, 0) == 0 && PlayOne(0, 1, 0, 20, 30, 0) == 0 && PlayOne(0, 0, 0, 1, 30, 0) == 0
            && AtOnce(1, 0, 0) == 1 && AtOnce(1, 0, 1) == 0 && AtOnce(1, 1, 0) == 0 && AtOnce(0, 0, 0) == 0
            && t.Contains("\"when\": \"(canWeave || gcdHeld) && inCombat && playOneNow\"") && Def("optCardsOnTrash") == "1"
            && Def("lordNow").Contains("(cd(Divination) > 10 || !planZone && holdDiv)")
            && System.Text.RegularExpressions.Regex.Matches(t, @"\|\| cardsAtOnce\)").Count == 4);
    }
}
var res = (System.Resources.ResourceManager)wrath.GetType("WrathCombo.Resources.Localization.Presets.CustomComboPresets", true)!
    .GetProperty("ResourceManager", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(null)!;
E2E("UI name", res.GetString("SAM_ST_CustomRules_Name", System.Globalization.CultureInfo.InvariantCulture) == "Custom Rules - Single Target");

// ---- Sage: four modes, heal/raidwide functions, targets, and the four example files (args[3..]) ----
string[] sgeModes = ["SGE_ST_CustomRules", "SGE_AoE_CustomRules", "SGE_STHeal_CustomRules", "SGE_AoEHeal_CustomRules"];
(bool aoe, bool heal)[] sgeAuto = [(false, false), (true, false), (false, true), (true, true)];
uint[][] sgeButtons = [[24283u, 24306u, 24312u], [24297u, 24315u], [24284u], [24286u]];
for (var i = 0; i < sgeModes.Length; i++)
{
    var m = sgeModes[i];
    E2E($"{m} = {14090 + i}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == 14090 + i && Attr(m, "CustomRulesCombo") is not null);
    var auto = Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).ToList();
    E2E($"{m} AutoAction({sgeAuto[i].aoe}, {sgeAuto[i].heal})", auto.SequenceEqual([sgeAuto[i].aoe, sgeAuto[i].heal]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's buttons", rep.SequenceEqual(sgeButtons[i]), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
}
E2E("SGE Custom Rules modes have no conflicts", sgeModes.All(m => Attr(m, "ConflictingCombosAttribute") is null));
E2E("SGE Simple/Advanced don't conflict with Custom Rules", !Conflicts("SGE_ST_Simple_DPS").Contains("SGE_ST_CustomRules") && !Conflicts("SGE_ST_Advanced_DPS").Contains("SGE_ST_CustomRules") && !Conflicts("SGE_AoE_Advanced_Heal").Contains("SGE_AoEHeal_CustomRules") && !Conflicts("SGE_Retarget_Diagnosis").Contains("SGE_STHeal_CustomRules"));
E2E("SGE Custom Rules evaluated before Simple/Advanced", (int)Enum.Parse(presetType, "SGE_ST_CustomRules") > (int)Enum.Parse(presetType, "SGE_ST_Simple_DPS") && (int)Enum.Parse(presetType, "SGE_AoEHeal_CustomRules") > (int)Enum.Parse(presetType, "SGE_AoE_Advanced_Heal"));
E2E("UI order: SGE Custom Rules between Simple and Advanced", Order("SGE_AoE_Simple_Heal") < Order("SGE_ST_CustomRules") && Order("SGE_AoEHeal_CustomRules") < Order("SGE_ST_Advanced_DPS"));

var sgeSymbols = symbolsType.GetMethod("For")!.Invoke(null, ["SGE"])!;
var sgeGauge = Prop<IReadOnlyList<string>>(sgeSymbols, "GaugeFields");
E2E("SGE gauge fields", sgeGauge.Contains("Addersgall") && sgeGauge.Contains("Addersting") && sgeGauge.Contains("AddersgallTimer") && sgeGauge.Contains("Eukrasia"), string.Join(", ", sgeGauge));

var builtins = wrath.GetType("WrathCombo.CustomRules.RuleBuiltins", true)!.GetMethod("Create")!.Invoke(null, [24283u])!;
var fnNames = ((IEnumerable)builtins.GetType().GetProperty("Keys")!.GetValue(builtins)!).Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
E2E("heal/party/raidwide functions registered", new[] { "partyAvgHp", "partyLowestHp", "partyBelow", "partyWith", "healHp", "healIsTank", "healHas", "tankHp", "tankHas", "ttIsParty", "ttIsTank", "ttIsSelf", "ttHp", "ttHas", "raidwide", "raidwideIn", "stackMarker", "tankbuster", "mp", "canRaise", "canEsuna", "hpWith", "hpWithRole", "partyJob", "coHealerAlive", "partyBelowShielded" }.All(fnNames.Contains));

// ---- Red Mage: two modes ----
foreach (var (m, id, aoe, buttons) in new[] { ("RDM_ST_CustomRules", 13030, false, new uint[] { 7503, 7524, 37004 }), ("RDM_AoE_CustomRules", 13230, true, new uint[] { 7509, 16526 }) })
{
    E2E($"{m} = {id}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == id && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction({aoe}, false)", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([aoe, false]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's buttons", rep.SequenceEqual(buttons), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
}
E2E("RDM Custom Rules modes have no conflicts and run first", Attr("RDM_ST_CustomRules", "ConflictingCombosAttribute") is null && Attr("RDM_AoE_CustomRules", "ConflictingCombosAttribute") is null
                                && !Conflicts("RDM_ST_SimpleMode").Contains("RDM_ST_CustomRules") && !Conflicts("RDM_ST_DPS").Contains("RDM_ST_CustomRules") && !Conflicts("RDM_AoE_DPS").Contains("RDM_AoE_CustomRules")
                                && (int)Enum.Parse(presetType, "RDM_ST_CustomRules") > (int)Enum.Parse(presetType, "RDM_ST_DPS") && (int)Enum.Parse(presetType, "RDM_AoE_CustomRules") > (int)Enum.Parse(presetType, "RDM_AoE_DPS"));
E2E("UI order: RDM Custom Rules between Simple and Advanced", Order("RDM_AoE_SimpleMode") < Order("RDM_ST_CustomRules") && Order("RDM_AoE_CustomRules") < Order("RDM_ST_DPS"));
var rdmGauge = Prop<IReadOnlyList<string>>(symbolsType.GetMethod("For")!.Invoke(null, ["RDM"])!, "GaugeFields");
E2E("RDM gauge fields", rdmGauge.Contains("WhiteMana") && rdmGauge.Contains("BlackMana") && rdmGauge.Contains("ManaStacks"), string.Join(", ", rdmGauge));
E2E("RDM examples embedded", new[] { "RDM_ST", "RDM_AoE" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));
{
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    List<object> RuleList(object set) => ((IEnumerable)Prop<object>(set, "Rules")).Cast<object>().ToList();
    int Index(List<object> rs, string name) => rs.FindIndex(r => Prop<string>(r, "Name") == name);
    object Rules(string file) => Prop<object>(Load(File.ReadAllText(Path.Combine(examples, file)), Path.Combine(examples, file)), "Set");
    Dictionary<string, string> Defines(string file) => ((IEnumerable)Prop<object>(Rules(file), "Defines")).Cast<object>()
        .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);

    // The finisher follows the mana (2026-10-31, user): Verflare whenever white is higher, Verholy whenever black is,
    // whatever procs are up; at equal mana Verflare only to fish for a missing Verfire.
    var st = RuleList(Rules("RDM_ST.json"));
    var flare = Prop<string>(st[Index(st, "Verflare")], "WhenSource");
    bool Flare(int w, int b, int stone, int fire) => Eval(flare, new() { ["stacks"] = "3", ["white"] = $"{w}", ["black"] = $"{b}", ["stone"] = $"{stone}", ["fire"] = $"{fire}" }) == 1;
    var procs = new[] { (0, 0), (1, 0), (0, 1), (1, 1) };
    E2E("RDM_ST: Verflare whenever white is higher, never when black is, whatever procs are up",
        procs.All(p => Flare(47, 36, p.Item1, p.Item2) && Flare(20, 19, p.Item1, p.Item2) && !Flare(36, 47, p.Item1, p.Item2) && !Flare(19, 20, p.Item1, p.Item2)));
    E2E("RDM_ST: at equal mana Verflare only with Verstone Ready and no Verfire Ready", Flare(30, 30, 1, 0) && !Flare(30, 30, 0, 0) && !Flare(30, 30, 0, 1) && !Flare(30, 30, 1, 1));
    E2E("RDM_ST: Verholy right after Verflare at three stacks", Index(st, "Verholy") == Index(st, "Verflare") + 1
        && Prop<string>(st[Index(st, "Verholy")], "WhenSource") == "stacks == 3");
    // Mana for the 2-minute burst (2026-12-31, user: "address the RDM mana overcapping"): the file pooled to 92-100 and the
    // free combo's finishers (+19 | +8) ran the gauge into the cap, mostly at Dancing Mad's 4:00 and 8:00 bursts. A paid combo
    // outside Embolden now goes whenever it leaves optBurstMana (42|42 at Manafication = 50|50 when the paid combo starts):
    // any 50|50 from 53 s before Embolden, 64 at 35 s, 73 in its last 24 s (the combo leaves 42 | 31, which the free combo's
    // finishers make 50|50), none in its last 15 s; the old line when no free combo is coming.
    {
        var sd = Defines("RDM_ST.json");
        string S(string x) => x.Replace("cd(Manafication)", "cdM");
        bool Safe(double lower, double cdE, int floor = 42, int manaHold = 0, double cdM = 0) => Eval("burstSafe", new()
        {
            ["burstSafe"] = S(sd["burstSafe"]), ["burstLine"] = S(sd["burstLine"]), ["noFree"] = S(sd["noFree"]), ["comboBy"] = sd["comboBy"],
            ["optBurstMana"] = $"{floor}", ["lower"] = $"{lower}", ["cdE"] = $"{cdE}", ["manaHpHold"] = $"{manaHold}", ["cdM"] = $"{cdM}",
        }) == 1;
        E2E("RDM_ST: a paid combo outside Embolden whenever the burst stays covered (optBurstMana 42): 50|50 far from Embolden, 65 at 35 s, 73 in its last 24 s, none in its last 15 s",
            sd["optBurstMana"] == "42" && sd["comboBy"] == "15" && !sd.ContainsKey("need")
            && Safe(50, 60) && Safe(50, 54) && !Safe(50, 50) && !Safe(64, 35) && Safe(65, 35) && !Safe(72, 24) && Safe(73, 24) && !Safe(72, 16) && Safe(73, 15)
            && !Safe(100, 14.9) && !Safe(100, 5) && !Safe(100, 0));
        E2E("RDM_ST: optBurstMana 50 keeps 50|50 at Manafication (81 in Embolden's last 16 s); with Manafication held or not back in time, the old line (92 less 0.8 a second)",
            !Safe(80, 20, 50) && Safe(81, 20, 50) && !Safe(72, 35, 50) && Safe(73, 35, 50)
            && !Safe(86, 20, 42, 1) && Safe(87, 20, 42, 1) && !Safe(86, 20, 42, 0, 30) && Safe(87, 20, 42, 0, 30) && Safe(73, 20, 42, 0, 19));
        E2E("RDM_ST: a combo starts free under Manafication, at 50|50 under Embolden or with the burst held, else only with the burst covered",
            sd["startCombo"].EndsWith("(buff(MagickedSwordplay) || lower >= 50 && !p2Keep && (inBuff || holdBurst || embHpHold || !learned(Embolden) || burstSafe))")
            && sd["burstSafe"] == "cdE >= comboBy && lower >= burstLine");
    }
    // The burst without a weave window (2027-01-01, user: "figure out why manafication didn't go off at the 4 minute mark,
    // forcing a manual trigger"): Manafication and Embolden were weave-only, so with the GCD ready and nothing instant next
    // (a cast held for movement, or Embolden already up by hand) the button could not give them. At 2:06 of the 15:02 pull
    // Embolden went by hand, the file started a paid combo under it, and Manafication came 10 s late, after Scorch.
    {
        var sd = Defines("RDM_ST.json");
        const string manaName = "Manafication (no weave window: Embolden is up without it, or the burst is due on the move)";
        const string embName = "Embolden (no weave window: on the move, Manafication not leading)";
        string S(string x) => x.Replace("buff(PrefulgenceReady)", "pref").Replace("buff(MagickedSwordplay)", "sword").Replace("cd(Manafication)", "cdM");
        var mana = S(Prop<string>(st[Index(st, manaName)], "WhenSource")); var emb = S(Prop<string>(st[Index(st, embName)], "WhenSource"));
        Dictionary<string, string> State(params (string K, string V)[] over)
        {
            var d = new Dictionary<string, string>
            {
                ["noWeave"] = "1", ["heldMoving"] = "0", ["hasTarget"] = "1", ["busy"] = "0", ["pref"] = "0", ["sword"] = "0", ["holdBurst"] = "0", ["manaHpHold"] = "0",
                ["embHpHold"] = "0", ["openerPre"] = "0", ["dashRoom"] = "0", ["inBuff"] = "0", ["optRushManafication"] = "0", ["cdE"] = "30", ["cdM"] = "0", ["distance"] = "2",
            };
            foreach (var (k, v) in over) d[k] = v;
            return d;
        }
        bool M(params (string K, string V)[] over) => Eval(mana, State(over)) == 1;
        bool E(params (string K, string V)[] over) => Eval(emb, State(over)) == 1;
        E2E("RDM_ST: the no-weave Manafication and Embolden sit right behind the woven ones, ahead of every GCD rule, and are not weave-only",
            Index(st, manaName) == Index(st, "Embolden") + 1 && Index(st, embName) == Index(st, "Embolden") + 2 && Index(st, embName) < Index(st, "Enchanted Riposte (start the combo)")
            && !Prop<bool>(st[Index(st, manaName)], "Weave") && !Prop<bool>(st[Index(st, embName)], "Weave") && Prop<bool>(st[Index(st, "Manafication (between combos)")], "Weave")
            && sd["noWeave"] == "inCombat && !casting && remainingGcd < 0.5 && !instantNext" && sd["heldMoving"] == "noWeave && moving && movingTime >= 0.5");
        E2E("RDM_ST: Embolden up without Manafication and nothing to weave behind: Manafication before a paid combo; never mid-combo, with an instant next, or held",
            M(("inBuff", "1")) && !M() && !M(("inBuff", "1"), ("noWeave", "0")) && !M(("inBuff", "1"), ("busy", "1")) && !M(("inBuff", "1"), ("pref", "1"))
            && !M(("inBuff", "1"), ("holdBurst", "1")) && !M(("inBuff", "1"), ("manaHpHold", "1")) && !M(("inBuff", "1"), ("openerPre", "1")) && !M(("inBuff", "1"), ("hasTarget", "0")));
        E2E("RDM_ST: the burst due on the move: Manafication without a weave in Embolden's last 5 s, within 20 y; Embolden only when Manafication is not leading",
            M(("heldMoving", "1"), ("cdE", "5")) && !M(("heldMoving", "1"), ("cdE", "6")) && !M(("heldMoving", "1"), ("cdE", "0"), ("embHpHold", "1")) && !M(("heldMoving", "1"), ("cdE", "3"), ("distance", "21"))
            && M(("heldMoving", "1"), ("cdE", "60"), ("optRushManafication", "1"))
            && E(("heldMoving", "1"), ("cdM", "30")) && E(("heldMoving", "1"), ("cdM", "0"), ("manaHpHold", "1")) && !E(("heldMoving", "1"), ("cdM", "3")) && !E(("cdM", "30"))
            && !E(("heldMoving", "1"), ("cdM", "30"), ("sword", "1")) && !E(("heldMoving", "1"), ("cdM", "30"), ("inBuff", "1")) && !E(("heldMoving", "1"), ("cdM", "30"), ("busy", "1"))
            && !E(("heldMoving", "1"), ("cdM", "30"), ("embHpHold", "1")) && !E(("heldMoving", "1"), ("cdM", "30"), ("holdBurst", "1")));
    }
    // The standard opener (2026-11-05, user: "add the standard opener as an option"; The Balance's, as Wrath's Standard):
    // off by default; step by step, Swiftcast after the Dualcast Verthunder, Fleche and Acceleration after the Swiftcast one,
    // Embolden, Manafication, Contre Sixte and Engagement only after the Acceleration one, and never the last Acceleration
    // charge before Embolden.
    {
        var sd = Defines("RDM_ST.json");
        string Sub(string x) => x.Replace("ready(Swiftcast)", "rSwift").Replace("buff(Swiftcast)", "bSwift").Replace("buff(Acceleration)", "bAccel")
            .Replace("charges(Acceleration)", "cAccel").Replace("ready(Embolden)", "rEmb").Replace("ready(Manafication)", "rMana");
        string W(string name) => Sub(Prop<string>(st[Index(st, name)], "WhenSource"));
        bool At(string expr, int rSwift, int bSwift, int bAccel, int cAccel, int instant) => Eval(expr, new()
        {
            ["optStandardOpener"] = "1", ["inCombat"] = "1", ["combatTime"] = "4", ["rEmb"] = "1", ["rMana"] = "1", ["hasTarget"] = "1",
            ["rSwift"] = $"{rSwift}", ["bSwift"] = $"{bSwift}", ["bAccel"] = $"{bAccel}", ["cAccel"] = $"{cAccel}", ["instant"] = $"{instant}",
            ["opening"] = Sub(sd["opening"]), ["openerPre"] = Sub(sd["openerPre"]), ["accKeep"] = "0",
        }) == 1;
        var pre = "openerPre"; var swift = W("Swiftcast (standard opener)"); var accel = W("Acceleration (standard opener)");
        // Acceleration before the pull (2026-11-18, user: "Add an Acceleration precast ... as an option"; then "the wrath simple st default
        // clicks [it] off before the pull"): off by default, never with the standard opener; pressed before the Veraero III precast,
        // its Acceleration clicked off (statusOff) so the precast is still a hard cast; its Grand Impact after the Dualcast Verthunder
        // III, before Manafication's combo, outside any combo.
        string Wr(string name) => Prop<string>(st[Index(st, name)], "WhenSource");
        E2E("RDM_ST: Acceleration before the pull is an option, off by default; clicked off before the precast; its Grand Impact before the combo",
            sd["optPrepullAcceleration"] == "0" && sd["prepullAccel"] == "optPrepullAcceleration && !optStandardOpener"
            && Wr("Acceleration before the pull (option)").StartsWith("prepullAccel && !inCombat && countdown > 6 && countdown <= 25")
            && Wr("Acceleration off before the precast (option: its Grand Impact stays)") == "prepullAccel && !inCombat && countdown > 0 && buff(Acceleration)"
            && Prop<uint>(st[Index(st, "Acceleration off before the precast (option: its Grand Impact stays)")], "StatusOffId") == 1238
            && Prop<uint>(st[Index(st, "Acceleration off before the precast (option: its Grand Impact stays)")], "ActionId") == 1000004
            && Index(st, "Acceleration before the pull (option)") < Index(st, "Acceleration off before the precast (option: its Grand Impact stays)")
            && Index(st, "Acceleration off before the precast (option: its Grand Impact stays)") < Index(st, "Wait for the countdown")
            && Wr("Grand Impact (the countdown Acceleration's, before the combo)").StartsWith("prepullAccel && ")
            && Wr("Grand Impact (the countdown Acceleration's, before the combo)").EndsWith("!busy && !instantNext")
            && Index(st, "Grand Impact (the countdown Acceleration's, before the combo)") == Index(st, "Enchanted Riposte (start the combo)") - 1);
        E2E("RDM_ST: the standard opener is an option, off by default", sd["optStandardOpener"] == "0"
            && new[] { "Manafication (between combos)", "Embolden", "Contre Sixte", "Engagement" }.All(n => W(n).Contains("!openerPre")));
        E2E("RDM_ST: standard opener order: Swiftcast, then Fleche and Acceleration, then Embolden and Manafication",
            At(swift, 1, 0, 0, 2, 0) && !At(accel, 1, 0, 0, 2, 0) && At(pre, 1, 0, 0, 2, 0)          // after the Dualcast Verthunder
            && !At(swift, 0, 1, 0, 2, 1) && !At(accel, 0, 1, 0, 2, 1) && At(pre, 0, 1, 0, 2, 1)      // Swiftcast up: Fleche waits too
            && At(accel, 0, 0, 0, 2, 0) && At(pre, 0, 0, 0, 2, 0)                                     // after the Swiftcast Verthunder
            && At(pre, 0, 0, 1, 1, 1)                                                                 // Acceleration up
            && !At(pre, 0, 0, 0, 1, 0) && !At(accel, 0, 0, 0, 1, 0)                                   // after it: Embolden, the last charge kept
            && W("Fleche").Contains("!(opening && bSwift)"));
    }
    // Both Acceleration charges for Dancing Mad's two long runs (2026-11-18, user: "Ensure that both charges of Acceleration are
    // available during extended movement"): no press while the spent charge would still be recharging at the second Graven
    // Image's run (Graven Image #2 + 9.8 s; #1 + 60.8; before it, 87.3 s of combat) or Bowels of Agony's (+7.0; Aero III Assault
    // + 68.2); moving before them uses Swiftcast, else holds. The plan layer mirrors it.
    {
        var sd = Defines("RDM_ST.json");
        string Sub(string x) => x.Replace("castsSeen(GravenImage)", "cGI").Replace("sinceCast(GravenImage)", "sGI").Replace("castsSeen(BowelsOfAgony)", "cBoA")
            .Replace("sinceCast(BowelsOfAgony)", "sBoA").Replace("castsSeen(AeroIIIAssault)", "cAero").Replace("sinceCast(AeroIIIAssault)", "sAero")
            .Replace("castsSeen(LightOfJudgment)", "cLoJ").Replace("sinceCast(LightOfJudgment)", "sLoJ")
            .Replace("chargeCd(Acceleration)", "ccAccel").Replace("charges(Acceleration)", "cAccel");
        bool Keep(double combat, int cGI, double sGI, int cAero, double sAero, int cBoA, double sBoA, int charges, double chargeCd, int zone = 1363, int cLoJ = 3, double sLoJ = 999) => Eval(Sub(sd["accKeep"]), new()
        {
            ["optAccelForRuns"] = "1", ["inCombat"] = "1", ["zone"] = $"{zone}", ["combatTime"] = $"{combat}", ["cGI"] = $"{cGI}", ["sGI"] = $"{sGI}", ["cAero"] = $"{cAero}",
            ["sAero"] = $"{sAero}", ["cBoA"] = $"{cBoA}", ["sBoA"] = $"{sBoA}", ["cAccel"] = $"{charges}", ["ccAccel"] = $"{chargeCd}", ["cLoJ"] = $"{cLoJ}", ["sLoJ"] = $"{sLoJ}",
            ["runIn"] = Sub(sd["runIn"]),
        }) == 1;
        string Wr(string name) => Prop<string>(st[Index(st, name)], "WhenSource");
        var mit = Defines("DMU_Mit_RDM.json");
        E2E("RDM_ST: both Acceleration charges kept for Dancing Mad's second Graven Image and Bowels of Agony runs",
            sd["optAccelForRuns"] == "1"
            && !Keep(20, 0, 999, 0, 999, 0, 999, 2, 0, cLoJ: 0)   // 0:20, two charges: one spent now is back by the run (67 s away)
            && Keep(33, 1, 6.5, 0, 999, 0, 999, 2, 0, cLoJ: 0)    // 0:33: 54 s to the run, a charge spent now would not be
            && Keep(20, 0, 999, 0, 999, 0, 999, 1, 20, cLoJ: 0)   // 0:20, one charge, the other back in 20 s: spending it leaves 75 s
            && !Keep(20, 0, 999, 0, 999, 0, 999, 1, 5, cLoJ: 0)   // ... back in 5 s: 60 s, in time
            && Keep(85, 2, 5, 0, 999, 0, 999, 2, 0, cLoJ: 1)      // Graven Image #2 + 5: the run is 4.8 s away
            && !Keep(88, 2, 10.5, 0, 999, 0, 999, 2, 0, cLoJ: 1)  // + 10.5: the run is on, spend them
            && !Keep(100, 3, 1, 0, 999, 0, 999, 2, 0, cLoJ: 1)    // the third Graven Image: no run
            && !Keep(340, 3, 200, 0, 999, 0, 999, 1, 30, cLoJ: 3, sLoJ: 3)   // the third Light of Judgment + 3: one charge, the other back in
                                                                             // 30 s: both back 85 s after spending it, the run is 112 s away
            && Keep(347, 3, 200, 0, 999, 0, 999, 1, 50, cLoJ: 3, sLoJ: 10)   // + 10, back in 50 s: both back in 105 s, the run 105.4 s away
                                                                             // (with the 1 s margin, too late)
            && !Keep(340, 3, 200, 0, 999, 0, 999, 2, 0, cLoJ: 3, sLoJ: 3)    // ... two charges: one spent is back in 55 s
            && !Keep(390, 3, 300, 1, 5, 0, 999, 2, 0)              // Aero III Assault + 5: the Bowels run is 63 s away
            && Keep(410, 3, 300, 1, 20, 0, 999, 2, 0)              // + 20: 48 s away
            && Keep(450, 3, 300, 1, 65, 1, 4, 2, 0)                // Bowels of Agony + 4: 3 s away
            && !Keep(454, 3, 300, 1, 69, 1, 7.5, 2, 0)             // + 7.5: the run is on
            && !Keep(33, 1, 6.5, 0, 999, 0, 999, 2, 0, 1122)       // other zones: never
            && Wr("Acceleration for movement").EndsWith("&& !accKeep") && Wr("Swiftcast for movement").Contains("(charges(Acceleration) == 0 || accKeep)")
            && Wr("Acceleration (on cooldown, above the held charges)").EndsWith("&& !accKeep") && Wr("Acceleration (standard opener)").EndsWith("&& !accKeep")
            && Wr("Acceleration (standard opener: the second charge in Embolden)").EndsWith("&& !accKeep")
            && mit["runIn"] == sd["runIn"] && mit["accKeep"] == sd["accKeep"] && mit["gcdHeld"].Contains("(charges(Acceleration) == 0 || accKeep)"));
    }
    // Every single-target and AoE DPS file targets the nearest enemy in combat when nothing is targeted (2026-11-18, user: "ensure
    // all *_ST.json and *_ST_DPS.json have an auto target nearest hostile option ... include the AoE files as well"): the option
    // (on, labelled), and as the first rule a Wait that sets the target, only in combat with nearestEnemy.
    {
        var dpsFiles = Directory.GetFiles(examples, "*.json").Select(Path.GetFileName).Where(n => n!.EndsWith("_ST.json") || n.EndsWith("_ST_DPS.json")
            || n.EndsWith("_AoE.json") || n.EndsWith("_AoE_DPS.json")).Cast<string>().OrderBy(n => n).ToList();
        var bad = new List<string>();
        foreach (var dpsFile in dpsFiles)
        {
            var rs = RuleList(Rules(dpsFile));
            var first = rs[0];
            var raw = File.ReadAllText(Path.Combine(examples, dpsFile));
            if (Defines(dpsFile).GetValueOrDefault("optTargetNearest") != "1" || !raw.Contains("\"optTargetNearest\": { \"label\": \"No target: target the nearest enemy\"")
                || Prop<string>(first, "Name") != "Target the nearest enemy (option: nothing targeted)" || Prop<object>(first, "SetTarget").ToString() != "Nearest"
                || Prop<string>(first, "WhenSource") != "optTargetNearest && inCombat && nearestEnemy" || Prop<uint>(first, "ActionId") != 1000004)
                bad.Add(dpsFile);
        }
        E2E($"all {dpsFiles.Count} single-target and AoE DPS files: nearest-enemy targeting option, on, first rule{(bad.Count > 0 ? ": missing in " + string.Join(", ", bad) : "")}",
            dpsFiles.Count >= 17 && bad.Count == 0);
    }
    // Sage's tank shield for Addersting has its own count (2026-11-19, user: "Are the number of charges of addersting configurable
    // before shielding tanks ... add it"): optTankShieldSting (default 2, the old behaviour), separate from Toxikon's reserve, and
    // the plan's spare-Eukrasia check follows its mirror.
    {
        var sd = Defines("SGE_ST_DPS.json"); var md = Defines("DMU_Mit_SGE.json");
        var sgeRules = RuleList(Rules("SGE_ST_DPS.json")); var mitRules = RuleList(Rules("DMU_Mit_SGE.json"));
        var sgeText = File.ReadAllText(Path.Combine(examples, "SGE_ST_DPS.json")); var mitText = File.ReadAllText(Path.Combine(examples, "DMU_Mit_SGE.json"));
        E2E("SGE: the tank shield below optTankShieldSting Addersting (default 2), not Toxikon's reserve; the plan's mirror the same",
            sd.GetValueOrDefault("optTankShieldSting") == "2" && md.GetValueOrDefault("optTankShieldSting") == "2"
            && sd["tankShieldWanted"].Contains("sting < optTankShieldSting") && !sd["tankShieldWanted"].Contains("optStingReserve")
            && Prop<string>(mitRules[Index(mitRules, "Eukrasian Prognosis (planned shields)")], "WhenSource").Contains("sting >= optTankShieldSting")
            && !Prop<string>(mitRules[Index(mitRules, "Eukrasian Prognosis (planned shields)")], "WhenSource").Contains("sting >= 2")
            && sgeText.Contains("\"optTankShieldSting\": { \"label\": \"Tank shield below Addersting\"") && mitText.Contains("\"optTankShieldSting\": { \"label\": \"Tank shield below Addersting")
            && Index(sgeRules, "Eukrasia for the tank shield (Addersting below the tank shield count)") >= 0);
    }
    // Gunbreaker spends the cartridges the next No Mercy won't need (2026-11-23, user: "Use burst strike > Continuation to
    // increase DPS if not holding for a No Mercy Window"): after the spend, the Solid Barrels before the Gnashing Fang setup
    // (nmCd - 7.5) must still make 3; Dancing Mad's downtime (198-209 s; the first Forsaken +153.8 to +200 s) builds none.
    {
        var gd = Defines("GNB_ST.json");
        var gst = RuleList(Rules("GNB_ST.json"));
        string Sub(string x) => x.Replace("castsSeen(UltimateEmbrace)", "cUE").Replace("castsSeen(MysteryMagic)", "cMM").Replace("sinceCast(MysteryMagic)", "sMM")
            .Replace("castsSeen(Forsaken)", "cFs").Replace("firstCast(Forsaken)", "fFs").Replace("combo(BrutalShell)", "cBS").Replace("combo(KeenEdge)", "cKE")
            .Replace("chargeCd(GnashingFang)", "gfCd").Replace("charges(GnashingFang)", "gfCh");
        Dictionary<string, string> Env(int carts, double nmCd, int barrel, double combat = 60, int zone = 1122, int cMM = 0, double sMM = 999, int cUE = 0, int cFs = 0, double fFs = 0,
            int gfCh = 0, double gfCd = 0) => new()
        {
            ["gfCh"] = $"{gfCh}", ["gfCd"] = $"{gfCd}", ["step"] = "0", ["spareCart"] = Sub(gd["spareCart"]), ["gfSpare"] = Sub(gd["gfSpare"]),
            ["optSpendSpare"] = "1", ["inCombat"] = "1", ["nmUp"] = "0", ["carts"] = $"{carts}", ["nmCd"] = $"{nmCd}", ["gcd"] = "2.5", ["zone"] = $"{zone}",
            ["combatTime"] = $"{combat}", ["cMM"] = $"{cMM}", ["sMM"] = $"{sMM}", ["cUE"] = $"{cUE}", ["cFs"] = $"{cFs}", ["fFs"] = $"{fFs}",
            ["cBS"] = barrel == 1 ? "1" : "0", ["cKE"] = barrel == 2 ? "1" : "0",
            ["barrelIn"] = Sub(gd["barrelIn"]), ["rebuildTime"] = Sub(gd["rebuildTime"]), ["tSetup"] = Sub(gd["tSetup"]), ["gap1S"] = Sub(gd["gap1S"]),
            ["gap2S"] = Sub(gd["gap2S"]), ["downBeforeSetup"] = Sub(gd["downBeforeSetup"]),
        };
        bool Spare(int carts, double nmCd, int barrel, double combat = 60, int zone = 1122, int cMM = 0, double sMM = 999, int cUE = 0, int cFs = 0, double fFs = 0) =>
            Eval(Sub(gd["spareCart"]), Env(carts, nmCd, barrel, combat, zone, cMM, sMM, cUE, cFs, fFs)) == 1;
        // Which spare spender goes: "GF" (the Gnashing Fang rule), "BS" (Burst Strike) or "" (none).
        var gfWhen = Sub(Prop<string>(gst[Index(gst, "Gnashing Fang (spare charge and cartridge)")], "WhenSource")).Replace(" && !retain", "").Replace(" && hasTarget && inMelee", "");   // the Dancing Mad gauge hold (2026-12-29) is checked on its own
        var bsWhen = Sub(Prop<string>(gst[Index(gst, "Burst Strike (spare cartridge)")], "WhenSource")).Replace(" && !retain", "").Replace(" && hasTarget && inMelee", "");   // the Dancing Mad gauge hold (2026-12-29) is checked on its own
        string Pick(int carts, double nmCd, int gfCh, double gfCd)
        {
            var env = Env(carts, nmCd, 3, gfCh: gfCh, gfCd: gfCd); env["gfHeld"] = Sub(gd["gfHeld"]);
            return Eval(gfWhen, env) == 1 ? "GF" : Eval(bsWhen, env) == 1 ? "BS" : "";
        }
        E2E("GNB_ST: Burst Strike on a spare cartridge only when the next No Mercy still gets 3 (Dancing Mad downtime not counted)",
            gd["optSpendSpare"] == "1"
            && Spare(3, 40, 3)                       // 32.5 s to the setup, 12.5 s to rebuild one: spend
            && !Spare(3, 18, 3)                      // 10.5 s to the setup: keep
            && !Spare(1, 30, 3)                      // two to rebuild after spending, 27.5 s > 22.5 s: keep
            && Spare(1, 40, 3)                       // 32.5 s >= 27.5 s: spend
            && !Spare(3, 12, 3)                      // the setup's own rules from 13 s
            && Spare(3, 80, 3, 160, 1363, 2)         // end of Phase 1, No Mercy held 80 s: the 11 s gap still leaves 61.5 s
            && !Spare(3, 25, 3, 190, 1363, 3, 8.2)   // 17.5 s to the setup with Kefka gone 8-19 s of it: 9.5 s < 12.5 s, keep
            && Spare(3, 25, 3, 190, 1122, 3, 8.2)    // the same outside Dancing Mad: spend
            && !Spare(2, 50, 3, 380, 1363, 3, 200, 1, 1, 150)   // Phase 2 end: 42.5 s to the setup, 42.5 s of it the 6:22-7:08 gap: keep
            && Index(gst, "Gnashing Fang (spare charge and cartridge)") == Index(gst, "Burst Strike (Bloodfest ending)") + 1
            && Index(gst, "Burst Strike (spare cartridge)") == Index(gst, "Gnashing Fang (spare charge and cartridge)") + 1
            && Prop<string>(gst[Index(gst, "Burst Strike (spare cartridge)")], "WhenSource") == "spareCart && step == 0 && gfHeld && hasTarget && inMelee && !retain");
        // The spare cartridge goes on Gnashing Fang when a charge is spare too, on Burst Strike when Gnashing Fang is on cooldown
        // or held for No Mercy (user, 2026-11-23).
        E2E("GNB_ST: a spare cartridge goes on Gnashing Fang when its charge is spare, else (on cooldown or held for No Mercy) Burst Strike",
            Pick(3, 40, 0, 12) == "BS"              // Gnashing Fang on cooldown
            && Pick(3, 40, 2, 0) == "GF"            // both charges, No Mercy 40 s away: one is spare
            && Pick(3, 20, 2, 0) == "BS"            // both charges, No Mercy 20 s away: both kept for the setup and the window
            && Pick(3, 40, 1, 10) == "GF"           // one charge, the next back at 10 s (setup) and 40 s (in the window)
            && Pick(3, 40, 1, 25) == "BS"           // the one after back at 55 s, after the window's +12 s: held
            && Pick(3, 18, 1, 5) == ""              // the cartridge isn't spare: neither
            && Pick(1, 37, 2, 0) == "BS"            // 29.5 s to the setup: spare for Burst Strike (27.5 s), not for the combo's two GCDs more (32.5 s)
            && Pick(1, 32, 2, 0) == "");            // 24.5 s: not even for Burst Strike
    }
    var aoe = RuleList(Rules("RDM_AoE.json"));
    E2E("RDM_AoE: Verflare only when white is higher", Prop<string>(aoe[Index(aoe, "Verflare")], "WhenSource") == "stacks == 3 && !blackHigher"
        && Defines("RDM_AoE.json")["blackHigher"] == "black >= white");

    // 2026-11-28 (user: "address the oGCD clipping in the opener and optimize for burst at the end of P2 to avoid enrage while
    // retaining cooldowns for P3 if they're not needed"; RuleSim scripts/rdm_opener.py, dmu_p2_end.py). Phase 2's end: from the
    // third Light of Judgment to its enrage 44 s later the held Acceleration charge goes too (accKeep still applies); no paid
    // combo once Kefka is at 0 HP or the check has passed, until Phase 3 (its mana carries over); Manafication's free combo
    // still goes. The opener: Engagement's charges in separate weave windows; the dash room off by default.
    {
        var sd = Defines("RDM_ST.json");
        double Keep(double sLoJ, double hp, int swordplay, int doi = 0, int loj = 3, int fors = 1)
        {
            var d = new Dictionary<string, string>
            {
                ["p2Keep"] = sd["p2Keep"], ["p2Check"] = sd["p2Check"],
                ["p2End"] = sd["p2End"].Replace("castsSeen(Forsaken)", "cF").Replace("castsSeen(LightOfJudgment)", "cL").Replace("castsSeen(DefinitionOfInsanity)", "cD"),
                ["optP2Check"] = "1", ["zone"] = "1363", ["cF"] = $"{fors}", ["cL"] = $"{loj}", ["cD"] = $"{doi}",
                ["targetHp"] = $"{hp}", ["swordplay"] = $"{swordplay}"
            };
            foreach (var k in d.Keys.ToList())
                d[k] = d[k].Replace("sinceCast(LightOfJudgment)", $"{sLoJ}").Replace("buff(MagickedSwordplay)", "swordplay");
            return Eval("p2Keep", d);
        }
        string W(string name) => Prop<string>(st[Index(st, name)], "WhenSource");
        E2E("RDM_ST: Dancing Mad Phase 2 end (optP2Check, on): the held Acceleration before the check; no paid combo on a dead Kefka or after the check",
            sd["optP2Check"] == "1"
            && sd["p2End"] == "optP2Check && zone == 1363 && castsSeen(Forsaken) == 1 && castsSeen(LightOfJudgment) == 3 && castsSeen(DefinitionOfInsanity) == 0"
            && sd["p2Check"] == "p2End && sinceCast(LightOfJudgment) < 44" && sd["p2Push"] == "p2Check && targetHp > 0 && p2Left > 2.5"
            && sd["startCombo"].Contains("lower >= 50 && !p2Keep && (")
            && W("Acceleration (on cooldown, above the held charges)").Contains("charges(Acceleration) > if(p2Push, 0, optAccelerationHold)")
            && W("Acceleration (on cooldown, above the held charges)").EndsWith("&& !accKeep")
            && Keep(30, 5, 0) == 0 && Keep(30, 0, 0) == 1 && Keep(45, 3, 0) == 1 && Keep(45, 0, 1) == 0 && Keep(45, 0, 0, doi: 1) == 0
            && Keep(30, 0, 0, loj: 2) == 0 && Keep(30, 0, 0, fors: 2) == 0,
            sd.GetValueOrDefault("p2Keep"));
        E2E("RDM_ST: opener weaves: Engagement's charges in separate windows; the Corps-a-corps dash room an option, off",
            sd["engagePair"] == "justUsed(Engagement, 1.2)" && W("Engagement").EndsWith("&& !engagePair")
            && sd["optOpenerDashRoom"] == "0" && W("Embolden").EndsWith("&& !dashRoom")
            && sd["dashRoom"] == "optOpenerDashRoom && inCombat && combatTime < 6 && !inMelee && charges(Corpsacorps) >= 1 && justUsed(Manafication, 2)"
            && !Defines("DMU_Mit_RDM.json")["m2Short"].Split(" || ").Contains("m2Rr3"));
        // 2026-12-02 (user: "The RDM addle overlaps with the R2 addle at the beginning of P2 as fake melee"): the raidwide Addle
        // and Magick Barrier options stand down in Dancing Mad, where the plan file places both (they went into Ultimate
        // Embrace #1, Forsaken and Bowels of Agony on Dec 2, under R2's Addle and ahead of the plan's own rows).
        E2E("RDM_ST: Addle / Magick Barrier into a raidwide not in Dancing Mad (zone != 1363), as every other job's raidwide rule",
            W("Addle into a raidwide").StartsWith("optAddleOnRaidwide && zone != 1363 && ")
            && W("Magick Barrier into a raidwide").StartsWith("optBarrierOnRaidwide && zone != 1363 && "));
    }

    // DMU_Mit_RDM (2026-10-31, user): the first Addle lands before the first Double-trouble Trap (confetti) hit
    // (Mystery Magic #1 + 17.2) and lasts through the first Light of Judgment hit (+30.4): pressed from +15.0, right
    // before a cast too, and a hard cast that would start in the second before that window waits for it.
    var plan = RuleList(Rules("DMU_Mit_RDM.json"));
    var pd = Defines("DMU_Mit_RDM.json");
    E2E("DMU_Mit_RDM: confetti Addle window from Mystery Magic + 15.0, the hold from + 14.0",
        pd["dttMain"] == "castsSeen(MysteryMagic) == 1 && sinceCast(MysteryMagic) >= 15.0"
        && pd["dttSoon"] == "castsSeen(MysteryMagic) == 1 && sinceCast(MysteryMagic) >= 14.0 && sinceCast(MysteryMagic) < 15.0"
        && pd["dtt1"].StartsWith("dttMain || ") && pd["addleWhen"].StartsWith("dtt1 || "), $"{pd.GetValueOrDefault("dttMain")} | {pd.GetValueOrDefault("dttSoon")}");
    E2E("DMU_Mit_RDM: the confetti Addle may go right before a cast (shortAddle)", pd["shortAddle"].Split(" || ").Contains("dttMain"));
    var hold = Index(plan, "Hold the cast for Addle (plan)");
    E2E("DMU_Mit_RDM: a hard cast waits for the confetti Addle, right after the Addle rule", hold > 0 && hold == Index(plan, "Addle (plan)") + 1
        && Prop<uint>(plan[hold], "ActionId") == 1000004 && Prop<string>(plan[hold], "WhenSource").StartsWith("dttSoon && hardNext && "));
    // 2026-11-28 (user: a Red Mage in the M2 slot, "1 feint and 2 addles"; RuleSim scripts/dmu_addle_plan.py): the R2 caster
    // keeps the sheet's Addles, yours go in ten windows around them. Each window's edges, and that an Addle pressed in it
    // lands (0.6 s) by its first hit and lasts (15 s) past its last, from the hit times in six clears (s after the anchor).
    double M2At(string define, string anchor, int n, double t, string? other = null)
    {
        var src = pd[define].Replace($"castsSeen({anchor})", "aN").Replace($"sinceCast({anchor})", "aT");
        if (other is not null)
            src = src.Replace($"castsSeen({other})", "0").Replace($"sinceCast({other})", "999");
        return Eval(define, new() { [define] = src, ["aN"] = $"{n}", ["aT"] = $"{t}" });
    }
    var addleRule = plan[Index(plan, "Addle (plan)")];
    var m2Names = pd["m2Addle"].Split(" || ");
    E2E("DMU_Mit_RDM: fake melee (optSlot 2, or Auto with the M2 party role): ten Addle windows around R2's sheet Addles; R2's windows unchanged",
        pd["optSlot"] == "0" && pd["m2"] == "optSlot == 2 || optSlot == 0 && partyRole == 6" && pd["planAddle"] == "if(m2, m2Addle, addleWhen)" && pd["planShort"] == "if(m2, m2Short, shortAddle)"
        && m2Names.Length == 10 && m2Names.All(pd.ContainsKey) && pd["m2Short"].Split(" || ").All(m2Names.Contains)
        && Prop<string>(addleRule, "WhenSource").Contains("planShort && beforeCast) && planAddle && hasTarget")
        && Prop<string>(plan[hold], "WhenSource").EndsWith("&& !m2"),
        pd.GetValueOrDefault("m2Addle"));
    E2E("DMU_Mit_RDM: fake melee windows land before each first hit and last past each last hit (six clears' hit times)",
        M2At("m2Rr3", "RevoltingRuinIII", 1, 4.3) == 1 && M2At("m2Rr3", "RevoltingRuinIII", 1, 4.4) == 0 && M2At("m2Rr3", "RevoltingRuinIII", 2, 1) == 0
        && M2At("m2Loj2", "RevoltingRuinIII", 2, 24.7) == 0 && M2At("m2Loj2", "RevoltingRuinIII", 2, 24.8) == 1 && M2At("m2Loj2", "RevoltingRuinIII", 2, 27.7) == 1
        && M2At("m2Loj2", "RevoltingRuinIII", 2, 27.8) == 0 && 24.8 + 15.6 > 40.3 && 27.7 + 0.6 <= 28.4
        && M2At("m2Towers", "PastsEnd", 1, 3.2, "FuturesEnd") == 0 && M2At("m2Towers", "PastsEnd", 1, 3.3, "FuturesEnd") == 1
        && M2At("m2Towers", "FuturesEnd", 1, 6.0, "PastsEnd") == 1 && M2At("m2Towers", "FuturesEnd", 1, 6.1, "PastsEnd") == 0
        && M2At("m2Towers", "PastsEnd", 2, 4.0, "FuturesEnd") == 0 && 3.3 + 15.6 > 18.8 && 6.0 + 0.6 <= 6.7
        && M2At("m2Wings", "WingsOfDestruction", 1, 5.8) == 0 && M2At("m2Wings", "WingsOfDestruction", 1, 5.9) == 1
        && M2At("m2Wings", "WingsOfDestruction", 2, 3.4) == 1 && M2At("m2Wings", "WingsOfDestruction", 2, 3.5) == 0 && 5.9 + 15.6 > 21.4 && 10.1 + 3.4 + 0.6 <= 14.2
        && M2At("m2Cyclone", "Trance", 1, 16.9) == 0 && M2At("m2Cyclone", "Trance", 1, 31.4) == 1 && M2At("m2Cyclone", "Trance", 1, 31.5) == 0 && 31.4 + 0.6 <= 32.1
        && M2At("m2Quakes", "SlapHappy", 4, 5.2) == 0 && M2At("m2Quakes", "SlapHappy", 4, 5.3) == 1 && M2At("m2Quakes", "SlapHappy", 4, 9.9) == 1
        && M2At("m2Quakes", "SlapHappy", 3, 6.0) == 0 && 5.3 + 15.6 > 20.8 && 9.9 + 0.6 <= 10.6
        && M2At("m2KnockDown", "KnockDown", 1, 0) == 1 && M2At("m2KnockDown", "KnockDown", 1, 10.0) == 0 && 9.9 + 0.6 <= 10.55
        && M2At("m2Upsurge2", "UltimaUpsurge", 2, 4.3) == 1 && M2At("m2Upsurge2", "UltimaUpsurge", 1, 1) == 0 && 4.3 + 0.6 <= 5.0
        && M2At("m2Celestriad", "CatastrophicChoice", 1, 1.4) == 0 && M2At("m2Celestriad", "CatastrophicChoice", 1, 4.2) == 1
        && M2At("m2Celestriad", "CatastrophicChoice", 1, 4.3) == 0 && 1.5 + 15.6 > 17.0 && 4.2 + 0.6 <= 4.9
        && M2At("m2Forsaken", "Forsaken", 2, 7.7) == 0 && M2At("m2Forsaken", "Forsaken", 2, 9.3) == 1 && M2At("m2Forsaken", "Forsaken", 2, 9.4) == 0
        && M2At("m2Forsaken", "Forsaken", 5, 8.0) == 0 && 7.8 + 15.6 > 23.3 && 9.3 + 0.6 <= 10.0
        // the 90 s recast between the tight pairs: Black Hole Earthquakes -> Knock Down's first hit (93.2 s later), Celestriad ->
        // Forsaken hits 1-4 (85.9 s later)
        && 5.3 + 90 <= 93.2 + 4.4 && 1.5 + 90 <= 85.9 + 9.3);
    // 2026-11-30 (user: "What about MT,OT,H1,H2,M1,M2,R1,R2 assignments?" / "Make it so"): the partyRole value reads the
    // BossModReborn / BossMod party role from the plugin's saved configuration (PartyRoles.Parse), and each plan's slot option
    // defaults to Auto (0): that role when it fits the job's columns, else the old default column.
    {
        var roles = wrath.GetType("WrathCombo.CustomRules.PartyRoles")!;
        var parse = roles.GetMethod("Parse", BindingFlags.NonPublic | BindingFlags.Static)!;
        Dictionary<ulong, int> Parse(string json) => (Dictionary<ulong, int>)parse.Invoke(null, [json])!;
        var sample = Parse("{ \"Version\": 10, \"Payload\": { \"BossMod.PartyRolesConfig\": { \"AutoAssignOnDutyEnter\": true, \"Assignments\": {"
            + " \"18014398509481984\": \"MT\", \"18014398509481985\": \"OT\", \"18014398509481986\": \"M2\", \"18014398509481987\": \"R2\","
            + " \"18014398509481988\": \"Unassigned\", \"18014398509481989\": 3, \"18014398509481990\": 8, \"notAnId\": \"H1\" } } } }");
        E2E("PartyRoles.Parse: content ID to role (1 MT ... 8 R2) from a BossMod configuration; names or numbers, Unassigned and bad keys left out",
            sample.Count == 5 && sample[18014398509481984] == 1 && sample[18014398509481985] == 2 && sample[18014398509481986] == 6
            && sample[18014398509481987] == 8 && sample[18014398509481989] == 4
            && Parse("{}").Count == 0 && Parse("{ \"Payload\": { \"BossMod.AIConfig\": {} } }").Count == 0,
            string.Join(", ", sample.Select(kv => $"{kv.Key}={kv.Value}")));
        // The user's own BossModReborn configuration, when it is on this machine (1,400 assignments on 2026-11-30).
        var bmr = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "BossModReborn.json");
        if (File.Exists(bmr))
        {
            var mine = Parse(File.ReadAllText(bmr));
            E2E("PartyRoles.Parse reads this machine's BossModReborn.json: every role 1-8", mine.Count > 0 && mine.Values.All(v => v is >= 1 and <= 8),
                $"{mine.Count} assignments");
        }
        E2E("partyRole is a rule value", fnNames.Contains("partyRole"));
        double Slot(string file, string define, string option, int value, int role)
        {
            var d = Defines(file);
            return Eval(define, new() { [define] = d[define], [option] = $"{value}", ["partyRole"] = $"{role}" });
        }
        foreach (var f in new[] { "DMU_Mit_PLD.json", "DMU_Mit_GNB.json", "DMU_Mit_WAR.json" })
            E2E($"{f}: tank slot Auto (0, the default): OT with the OT party role, MT otherwise; 1 and 2 override",
                Defines(f)["optTankSlot"] == "0" && Slot(f, "ot", "optTankSlot", 0, 2) == 1 && Slot(f, "ot", "optTankSlot", 0, 1) == 0
                && Slot(f, "ot", "optTankSlot", 0, 0) == 0 && Slot(f, "ot", "optTankSlot", 0, 6) == 0
                && Slot(f, "ot", "optTankSlot", 1, 2) == 0 && Slot(f, "ot", "optTankSlot", 2, 1) == 1);
        foreach (var f in new[] { "DMU_Mit_SAM.json", "DMU_Mit_RPR.json" })
            E2E($"{f}: melee slot Auto (0, the default): M2 with the M2 party role, M1 otherwise; 1 and 2 override",
                Defines(f)["optMeleeSlot"] == "0" && Defines(f)["feintWhen"] == "if(m2, d2, d1)"
                && Slot(f, "m2", "optMeleeSlot", 0, 6) == 1 && Slot(f, "m2", "optMeleeSlot", 0, 5) == 0 && Slot(f, "m2", "optMeleeSlot", 0, 0) == 0
                && Slot(f, "m2", "optMeleeSlot", 1, 6) == 0 && Slot(f, "m2", "optMeleeSlot", 2, 5) == 1);
        E2E("DMU_Mit_RDM.json: slot Auto (0, the default): fake melee only with the M2 party role, R2 otherwise; 1 and 2 override",
            Slot("DMU_Mit_RDM.json", "m2", "optSlot", 0, 6) == 1 && Slot("DMU_Mit_RDM.json", "m2", "optSlot", 0, 8) == 0 && Slot("DMU_Mit_RDM.json", "m2", "optSlot", 0, 0) == 0
            && Slot("DMU_Mit_RDM.json", "m2", "optSlot", 1, 6) == 0 && Slot("DMU_Mit_RDM.json", "m2", "optSlot", 2, 8) == 1);
        E2E("the slot options' Auto choice shows the current role ({partyRole})",
            new[] { "DMU_Mit_PLD.json", "DMU_Mit_GNB.json", "DMU_Mit_WAR.json", "DMU_Mit_SAM.json", "DMU_Mit_RPR.json", "DMU_Mit_RDM.json" }
                .All(f => File.ReadAllText(Path.Combine(examples, f)).Contains("\"0\": \"Auto (BossMod party role: {partyRole})\"")));
    }
    // 2026-11-28 (user: "Make sure the MT positions have mitigations properly configured"): each tank plan turns its stance on as
    // MT whenever it is off (optMtStance, on; woven), and the MT's Light of Judgment #2 Reprisal goes from 1.0 s in all three (the
    // invulnerability takes the weave from 4.0 s); the Warrior's Shake It Off there to 4.8 s, at once from 3.6 s, as the Veil.
    foreach (var (f, name, id, buff) in new[] { ("DMU_Mit_PLD.json", "Iron Will (MT)", 28u, "IronWill"), ("DMU_Mit_GNB.json", "Royal Guard (MT)", 16142u, "RoyalGuard"),
                 ("DMU_Mit_WAR.json", "Defiance (MT)", 48u, "Defiance") })
    {
        var rs = RuleList(Rules(f)); var ds = Defines(f);
        var mtSt = rs.Single(r => Prop<string>(r, "Name") == name);
        E2E($"{f}: {name} whenever it is off (optMtStance, on), woven; the MT's Light of Judgment #2 Reprisal from 1.0 s",
            ds["optMtStance"] == "1" && ds["mtStance"] == "optMtStance && !ot" && Prop<uint>(mtSt, "ActionId") == id && Prop<bool>(mtSt, "Weave")
            && Prop<string>(mtSt, "WhenSource") == $"mtStance && !buff({buff})"
            && ds["mtLoj2Rep"] == "castsSeen(LightOfJudgment) == 2 && enemyCastIn(LightOfJudgment) < 4.0 && enemyCastIn(LightOfJudgment) > 0.4");
    }
    {
        var wr = RuleList(Rules("DMU_Mit_WAR.json")); var wd2 = Defines("DMU_Mit_WAR.json");
        var sioLast = wr.Single(r => Prop<string>(r, "Name") == "Shake It Off (Light of Judgment #2, MT, last chance)");
        E2E("DMU_Mit_WAR: Light of Judgment #2 as MT: Shake It Off to 4.8 s and at once from 3.6 s (as the Paladin's Veil)",
            wd2["mtLoj2Sio"].EndsWith("enemyCastIn(LightOfJudgment) > 0.2") && wd2["mtLoj2Last"] == Defines("DMU_Mit_PLD.json")["mtLoj2Last"]
            && Prop<uint>(sioLast, "ActionId") == 7388 && !Prop<bool>(sioLast, "Weave") && Prop<string>(sioLast, "WhenSource") == "optSheetMit && !ot && mtLoj2Last && !noHeal && !dispellable"
            && wr.IndexOf(sioLast) == wr.IndexOf(wr.Single(r => Prop<string>(r, "Name") == "Shake It Off (plan)")) + 1);
    }
    // 2026-12-03 (user: "Review the RDM pulls from last night and determine what mits the MT and OT used for Lightning III in
    // P3 and ensure their equivalents are aligned ... Determine whether they had any help from the healers"). RuleSim
    // scripts/dmu_thunder_mits.py, Dec 2's Paladin MT / Dark Knight OT pulls, five top clears and 192 pulls since Nov 1:
    // Exdeath's Thunder III casts come 11.1, 58.6, 17.2, 41.6 and 41.2 s apart; #2, #4 and #6 hit one tank 5.1 s in and the
    // other at 8.1 s, #3 and #5 one tank twice under its invulnerability. The #3 tank (set A) takes #2's first hit and #4's
    // and #6's second. Tanks pressed the 20 s mitigation before #2's and #6's cast, the 40% before #4's (inside the
    // Accretions' no-heal window, which opens 7.2 s before that cast) and the short one for their own hit.
    {
        var g = Defines("DMU_Mit_GNB.json"); var p = Defines("DMU_Mit_PLD.json"); var w = Defines("DMU_Mit_WAR.json");
        string Th(string s) => s.Replace("castsSeen(ThunderIII)", "cT").Replace("sinceCast(ThunderIII)", "sT").Replace("enemyCastIn(ThunderIII)", "iT").Replace("enemyCast(ThunderIII)", "eT");
        double At(Dictionary<string, string> d, string name, int cast, double since, int setA = 0, double castIn = 3) => Eval(name, new()
        {
            [name] = Th(d[name]), ["thunderSet"] = Th(d["thunderSet"]), ["thunderPre15"] = Th(d["thunderPre15"]), ["thunderPre20"] = Th(d["thunderPre20"]),
            ["bolideSetA"] = $"{setA}", ["holmSetA"] = $"{setA}", ["cT"] = $"{cast}", ["sT"] = $"{since}", ["iT"] = $"{castIn}", ["eT"] = castIn > 0 ? "1" : "0"
        });
        var all = new[] { g, p, w };
        E2E("DMU_Mit_GNB/PLD/WAR: Thunder III windows: the 20 s mitigation from 2.5 s before #2 and #6, the 40% from 5 s before #4, the rest from 0.3 s into #2, #4 and #6 (not #3, #5)",
            all.All(d => d["thunderPre20"] == g["thunderPre20"] && d["thunderPre15"] == g["thunderPre15"] && d["thunderMit"] == g["thunderMit"])
            && At(g, "thunderPre20", 1, 8.6) == 1 && At(g, "thunderPre20", 1, 8.5) == 0 && At(g, "thunderPre20", 1, 12) == 0 && At(g, "thunderPre20", 5, 38.7) == 1
            && At(g, "thunderPre20", 5, 42) == 0 && At(g, "thunderPre20", 3, 12.2) == 0 && At(g, "thunderPre15", 3, 12.2) == 1 && At(g, "thunderPre15", 3, 12.1) == 0
            && At(g, "thunderPre15", 3, 18) == 0 && At(g, "thunderPre15", 5, 15) == 0
            && At(g, "thunderMit", 2, 0.3) == 1 && At(g, "thunderMit", 2, 0.2) == 0 && At(g, "thunderMit", 4, 1) == 1 && At(g, "thunderMit", 6, 1) == 1
            && At(g, "thunderMit", 3, 1) == 0 && At(g, "thunderMit", 5, 1) == 0 && At(g, "thunderMit", 2, 4.2, castIn: 0.5) == 0
            && 11.1 - 8.6 + 8.1 <= 20 && 17.2 - 12.2 + 8.1 <= 15 && 41.2 - 38.7 + 8.1 <= 20 && 0.3 + 10 >= 8.1
            && g["oneMit"].Contains("|| thunderPre20 || thunderPre15 ||") && p["oneMit"].Contains("|| thunderPre20 || thunderPre15 ||")
            && w["oneMit"].Contains("|| thunderMit || thunderPre15 ||") && !w["oneMit"].Contains("thunderPre20")
            && g["twentyBig"].Contains("|| thunderPre20 ||") && w["rampBig"].EndsWith("|| thunderPair || thunderPre20"), g["thunderPre20"]);
        E2E("DMU_Mit_GNB/PLD/WAR: whose hit is first (set A: #2; set B: #4 and #6; a Paladin is set B), and the short mitigation timed for it",
            At(g, "thFirst", 2, 1, setA: 1) == 1 && At(g, "thFirst", 4, 1, setA: 1) == 0 && At(g, "thFirst", 6, 1, setA: 1) == 0
            && At(g, "thFirst", 2, 1) == 0 && At(g, "thFirst", 4, 1) == 1 && At(g, "thFirst", 6, 1) == 1
            && At(w, "thFirst", 2, 1, setA: 1) == 1 && At(w, "thFirst", 6, 1, setA: 1) == 0 && At(w, "thFirst", 2, 1) == 0 && At(w, "thFirst", 4, 1) == 1
            && At(p, "thFirst", 2, 1) == 0 && At(p, "thFirst", 4, 1) == 1 && At(p, "thFirst", 6, 1) == 1
            && g["hocWhen"].Contains("|| thunderSet && sinceCast(ThunderIII) >= if(thFirst, 1.4, 4.3) && sinceCast(ThunderIII) < 7.5 ||")
            && p["sheltronWhen"].Contains("|| thunderSet && sinceCast(ThunderIII) >= if(thFirst, 1.4, 4.4) && sinceCast(ThunderIII) < 7.4 ||")
            && w["bwWhen"].Contains("|| thunderSet && sinceCast(ThunderIII) >= if(thFirst, 1.4, 3.6) && sinceCast(ThunderIII) < 7.4 ||")
            // Clarity / Knight's Resolve: 4 s from the press. Stem the Flow: 4 s from 0.6 s after it.
            && 1.4 + 4 > 5.1 && 4.3 + 4 > 8.1 && 4.4 + 4 > 8.1 && 1.4 + 0.6 < 5.1 && 1.4 + 0.6 + 4 > 5.1 && 3.6 + 0.6 + 4 > 8.1 && 1.4 + 8 > 8.1,
            g["thFirst"]);
        var gr = RuleList(Rules("DMU_Mit_GNB.json")); var wr = RuleList(Rules("DMU_Mit_WAR.json"));
        string When(List<object> rs, string name) => Prop<string>(rs.Single(r => Prop<string>(r, "Name") == name), "WhenSource");
        E2E("DMU_Mit_GNB/WAR: Thunder III #4's own mitigation goes inside the Accretions' no-heal window (Great Nebula, Heart of Corundum, Bloodwhetting); the rest still waits",
            g["thunder4"] == w["thunder4"] && g["noHealSelf"] == "noHeal && !thunder4" && w["noHealSelf"] == g["noHealSelf"]
            && At(g, "thunder4", 3, 12.2) == 1 && At(g, "thunder4", 3, 12) == 0 && At(g, "thunder4", 4, 8.4) == 1 && At(g, "thunder4", 4, 8.5) == 0 && At(g, "thunder4", 2, 3) == 0
            && When(gr, "Great Nebula (buster, one)") == "oneMit && !anyMit && !noHealSelf && noBolide && !slotHold"
            && When(gr, "Heart of Corundum (buster)") == "hocWhen && !buff(HeartOfCorundum) && !noHealSelf && noBolide"
            && When(gr, "Great Nebula (buster)").Contains("&& !noHeal &&") && When(gr, "Heart of Corundum (other tank's buster)") == "hocCoWhen && !noHeal"
            && When(gr, "Aurora (big busters, last)").Contains("&& !noHeal &&")
            && When(wr, "Bloodwhetting (buster)") == "bwWhen && !buff(BloodwhettingDefenseLong) && !sioFirst && !noHealSelf && noHolm"
            && When(wr, "Thrill of Battle (buster)").Contains("&& !noHeal &&") && When(wr, "Nascent Flash (other tank's buster)") == "nfWhen && !noHeal"
            && w["sioWhen"].EndsWith("&& !noHeal"), g["thunder4"]);
        // 2026-12-04 (user: "audit the recent pulls as GNB MT, address clipping and mits"; scripts/tank_gcd_clips.py on the
        // user's 8 Gunbreaker MT pulls): 19 GCDs carried three oGCDs, the Continuation clipping in behind two plan presses
        // or one and No Mercy. Ahead of a buster the plan leaves the second weave of a GCD whose Continuation is pending
        // (slotHold; Aurora always), and the opener's stack waits for No Mercy or 7 s (rr3Go). Clarity of Corundum lands
        // 0.67 s after the press and lasts 4 s: Heart of Corundum for Revolting Ruin III #1 from 3.9 s (it reaches the
        // bigger second hit, +8.2 to +8.4, and pressed by 4.4 s the first, +5.1), earlier only when no weave window reaches
        // 3.9-4.4 s.
        {
            double Slot(int cont, double rem, int casting) => Eval("slotHold", new()
            {
                ["slotHold"] = g["slotHold"], ["late2"] = g["late2"].Replace("remainingGcd", "rem"), ["contDue"] = $"{cont}", ["rem"] = $"{rem}", ["busterCast"] = $"{casting}"
            });
            double Go(int nmReady, double ct) => Eval("rr3Go", new() { ["rr3Go"] = g["rr3Go"].Replace("ready(NoMercy)", "nm").Replace("combatTime", "ct"), ["rr3Pre"] = "1", ["nm"] = $"{nmReady}", ["ct"] = $"{ct}" });
            double Hoc(double since, double rem) => Eval("rr3HocT", new()
            {
                ["rr3HocT"] = g["rr3HocT"].Replace("sinceCast(RevoltingRuinIII)", "s"), ["rr3HocWait"] = g["rr3HocWait"].Replace("sinceCast(RevoltingRuinIII)", "s").Replace("remainingGcd", "rem"),
                ["s"] = $"{since}", ["rem"] = $"{rem}"
            });
            var guarded = new[] { "Great Nebula (buster)", "Rampart (buster)", "Camouflage (buster)", "Rampart (buster, one)", "Great Nebula (buster, one)", "Camouflage (buster, one)", "Sprint (Wings of Destruction bait)" };
            E2E("DMU_Mit_GNB: clipping: no second plan weave in a GCD whose Continuation is pending ahead of a buster (slotHold), the opener's stack after No Mercy or 7 s; Heart of Corundum for Revolting Ruin III #1 from 3.9 s",
                g["contDue"] == "buff(ReadyToRip) || buff(ReadyToTear) || buff(ReadyToGouge) || buff(ReadyToBlast)"
                && Slot(1, 1.2, 0) == 1 && Slot(1, 1.3, 0) == 0 && Slot(0, 0.8, 0) == 0 && Slot(1, 1.2, 1) == 0
                && guarded.All(n => When(gr, n).EndsWith("&& !slotHold")) && When(gr, "Aurora (big busters, last)").EndsWith("&& !late2")
                && When(gr, "Aurora (other tank's Revolting Ruin III)").EndsWith("&& !late2") && When(gr, "Reprisal (plan)").EndsWith("&& !(slotHold && wingsLate)")
                && new[] { "Superbolide (invulnerability busters)", "Heart of Corundum (buster)", "Heart of Corundum (other tank's buster)", "Heart of Light (plan)", "Royal Guard (MT)" }.All(n => !When(gr, n).Contains("slotHold") && !When(gr, n).Contains("late2"))
                && Go(1, 3) == 0 && Go(0, 3) == 1 && Go(1, 7) == 1 && g["twentyBig"].Contains("|| rr3Go && combatTime >= 3 ||") && g["nebulaBig"].StartsWith("rr3Go && combatTime >= 4 ||")
                // 2.5 s GCD, a weave window from 0.7 s after a GCD to 0.7 s before the next.
                && Hoc(3.9, 1.0) == 1 && Hoc(3.3, 1.5) == 0 && Hoc(3.3, 1.2) == 1 && Hoc(3.0, 0.8) == 1 && Hoc(2.5, 1.0) == 0 && Hoc(1.9, 0.8) == 0 && Hoc(2.0, 0.9) == 0 && Hoc(2.0, 1.9) == 1
                && 3.9 + 0.67 + 4 > 8.4 && 4.4 + 0.67 < 5.1 && 2.0 + 0.67 + 8 > 8.4
                && g["hocCoWhen"].Contains("rr3a && ot && sinceCast(RevoltingRuinIII) >= 3.9 ||") && !g.ContainsKey("nextWeave"), g["rr3HocT"]);
        }
        // The healers: Aquaveil / Exaltation and the two charges on sets #2, #4 and #6 only (#3 used to be in: 17.2 s before
        // #4, so a 60 s Aquaveil spent there was not back). The Sage (2026-12-04, user: "What do the top 5 sage clears do for
        // thunder iii mits?" / "reconcile and update"; scripts/dmu_thunder_presses.py): no planned Taurochole in #4's cast
        // (none of the five top Sages; one Addersgall there in the replay), and the Holos for #2, whose 0.9 s window late in
        // the bar was missed in 16 of the user's 39 pulls, still goes from the bar's end (4.7 s) to 11 s after the cast
        // started: its 20 s reach Tsunami (+23.7) and its 120 s are back for the Shockwave row (+133.6).
        var hw = Defines("DMU_Mit_WHM.json"); var ha = Defines("DMU_Mit_AST.json"); var hs = Defines("DMU_Mit_SGE.json");
        double Busters(int cast) => Eval("b", new() { ["b"] = Th(hw["thunderBusters"]), ["cT"] = $"{cast}", ["iT"] = "2.0", ["eT"] = "1" });
        var sr = RuleList(Rules("DMU_Mit_SGE.json"));
        double HolosAfter(int cast, double since, int casting) => Eval("h", new()
        {
            ["h"] = Th(hs["thunder2HolosAfter"]), ["cT"] = $"{cast}", ["sT"] = $"{since}", ["eT"] = $"{casting}"
        });
        E2E("DMU_Mit_WHM/AST: Thunder III tankbuster presses on sets #2, #4 and #6 only; DMU_Mit_SGE: no planned Taurochole for #4, Holos for #2 also from the bar's end to 11 s",
            hw["thunderBusters"] == ha["thunderBusters"] && Busters(2) == 1 && Busters(4) == 1 && Busters(6) == 1 && Busters(3) == 0 && Busters(5) == 0 && Busters(1) == 0
            && !hs.ContainsKey("optThunder4Tauro") && !hs.ContainsKey("thunder4Tauro") && sr.All(r => !Prop<string>(r, "Name").StartsWith("Taurochole (Thunder III"))
            && hs["holosWhen"].Contains("|| thunder2Holos || thunder2HolosAfter ||")
            && HolosAfter(2, 4.7, 0) == 1 && HolosAfter(2, 10.9, 0) == 1 && HolosAfter(2, 11, 0) == 0 && HolosAfter(2, 4.6, 1) == 0 && HolosAfter(2, 4.6, 0) == 0
            && HolosAfter(3, 6, 0) == 0 && HolosAfter(1, 6, 0) == 0
            && 11.0 + 20 > 23.7 && 11.0 + 120 < 133.6, hs["thunder2HolosAfter"]);
    }
}

// ---- Reaper: two modes ----
foreach (var (m, id, aoe, buttons) in new[] { ("RPR_ST_CustomRules", 12030, false, new uint[] { 24373 }), ("RPR_AoE_CustomRules", 12230, true, new uint[] { 24376 }) })
{
    E2E($"{m} = {id}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == id && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction({aoe}, false)", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([aoe, false]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's button", rep.SequenceEqual(buttons), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
}
E2E("RPR Custom Rules modes have no conflicts and run first", Attr("RPR_ST_CustomRules", "ConflictingCombosAttribute") is null && Attr("RPR_AoE_CustomRules", "ConflictingCombosAttribute") is null
                                && !Conflicts("RPR_ST_SimpleMode").Contains("RPR_ST_CustomRules") && !Conflicts("RPR_ST_AdvancedMode").Contains("RPR_ST_CustomRules") && !Conflicts("RPR_AoE_AdvancedMode").Contains("RPR_AoE_CustomRules")
                                && (int)Enum.Parse(presetType, "RPR_ST_CustomRules") > (int)Enum.Parse(presetType, "RPR_ST_AdvancedMode") && (int)Enum.Parse(presetType, "RPR_AoE_CustomRules") > (int)Enum.Parse(presetType, "RPR_AoE_AdvancedMode"));
E2E("UI order: RPR Custom Rules between Simple and Advanced", Order("RPR_AoE_SimpleMode") < Order("RPR_ST_CustomRules") && Order("RPR_AoE_CustomRules") < Order("RPR_ST_AdvancedMode"));
var rprGauge = Prop<IReadOnlyList<string>>(symbolsType.GetMethod("For")!.Invoke(null, ["RPR"])!, "GaugeFields");
E2E("RPR gauge fields", new[] { "Soul", "Shroud", "LemureShroud", "VoidShroud", "EnshroudedTimeRemaining" }.All(rprGauge.Contains), string.Join(", ", rprGauge));
E2E("RPR examples embedded", new[] { "RPR_ST", "RPR_AoE", "DMU_Mit_RPR" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));
{
    // DMU_Mit_RPR.json (2026-10-23): the Samurai plan's Feints unchanged, plus Arcane Crest windows; the job files'
    // raidwide Crest/Feint stand down in zone 1363.
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    object Rules(string file) => Prop<object>(Load(File.ReadAllText(Path.Combine(examples, file)), Path.Combine(examples, file)), "Set");
    List<object> RuleList(object set) => ((IEnumerable)Prop<object>(set, "Rules")).Cast<object>().ToList();
    object R(List<object> rs, string name) => rs.First(r => Prop<string>(r, "Name") == name);
    var planPath = Path.Combine(examples, "DMU_Mit_RPR.json");
    var planText = File.ReadAllText(planPath);
    var plan = Load(planText, planPath);
    var planSet = Prop<object>(plan, "Set");
    var planRules = RuleList(planSet);
    E2E("DMU_Mit_RPR: layer, zone 1363, replaces Slice + Spinning Scythe", Prop<bool>(planSet, "Layer") && Prop<string>(planSet, "WhenSource").Contains("1363")
        && ((HashSet<uint>)Prop<object>(planSet, "Replaces")).SetEquals([24373u, 24376u]));
    E2E("DMU_Mit_RPR: woven Feint (7549) and Arcane Crest (24404)", planRules.Count == 2 && Prop<uint>(R(planRules, "Feint (plan)"), "ActionId") == 7549
        && Prop<uint>(R(planRules, "Arcane Crest (plan)"), "ActionId") == 24404 && planRules.All(r => Prop<bool>(r, "Weave")));
    IEnumerable<string> FeintLines(string file) => File.ReadAllLines(Path.Combine(examples, file)).Select(l => l.Trim())
        .Where(l => l.StartsWith("\"d1") || l.StartsWith("\"d2") || l.StartsWith("\"feintWhen") || l.StartsWith("{ \"name\": \"Feint (plan)\""));
    E2E("DMU_Mit_RPR: Feint windows and rule are DMU_Mit_SAM's", FeintLines("DMU_Mit_RPR.json").Count() == 22 && FeintLines("DMU_Mit_RPR.json").SequenceEqual(FeintLines("DMU_Mit_SAM.json")));
    object Opt(object loaded, string name) => ((IEnumerable)Prop<object>(loaded, "Options")).Cast<object>().First(o => Prop<string>(o, "Name") == name);
    var slot = Opt(plan, "optMeleeSlot");
    E2E("DMU_Mit_RPR options: optMeleeSlot = 0 (Auto) with 3 choices, optCrest = 1", Prop<string>(slot, "Value") == "0" && Prop<string>(slot, "Label") == "Melee slot"
        && ((IEnumerable)Prop<object>(slot, "Choices")).Cast<object>().Count() == 3 && Prop<string>(Opt(plan, "optCrest"), "Value") == "1" && Prop<string>(Opt(plan, "optCrest"), "Label") == "Arcane Crest");
    var withOptions = engine.GetMethod("CompileWithOptions", BindingFlags.NonPublic | BindingFlags.Static)!;
    var m2 = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optMeleeSlot"] = "2", ["optCrest"] = "0" }])!;
    E2E("DMU_Mit_RPR compiles with optMeleeSlot = 2, optCrest = 0", Errors(m2).Count == 0 && Prop<string>(Opt(m2, "optMeleeSlot"), "Value") == "2", string.Join(" | ", Errors(m2)));
    var st = RuleList(Rules("RPR_ST.json"));
    var aoe = RuleList(Rules("RPR_AoE.json"));
    E2E("RPR_ST / RPR_AoE: raidwide Arcane Crest and Feint stand down in zone 1363",
        Prop<string>(R(st, "Arcane Crest into a raidwide"), "WhenSource").Contains("!dmu") && Prop<string>(R(st, "Feint into a raidwide"), "WhenSource").Contains("!dmu")
        && Prop<string>(R(aoe, "Arcane Crest into a raidwide"), "WhenSource").Contains("zone != 1363"));
}

// ---- Ninja: one mode (2026-12-13, user: "Make it so") ----
{
    const string m = "NIN_ST_CustomRules";
    E2E($"{m} = 10230, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == 10230 && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction(false, false)", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([false, false]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's button (Spinning Edge)", rep.SequenceEqual([2240u]), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
    E2E("NIN Custom Rules mode has no conflicts and runs first", Attr(m, "ConflictingCombosAttribute") is null
        && !Conflicts("NIN_ST_SimpleMode").Contains(m) && !Conflicts("NIN_ST_AdvancedMode").Contains(m)
        && (int)Enum.Parse(presetType, m) > (int)Enum.Parse(presetType, "NIN_ST_AdvancedMode"));
    E2E("UI order: NIN Custom Rules between Simple and Advanced", Order("NIN_AoE_SimpleMode") < Order(m) && Order(m) < Order("NIN_ST_AdvancedMode"));
    var ninGauge = Prop<IReadOnlyList<string>>(symbolsType.GetMethod("For")!.Invoke(null, ["NIN"])!, "GaugeFields");
    E2E("NIN gauge fields", new[] { "Ninki", "Kazematoi" }.All(ninGauge.Contains), string.Join(", ", ninGauge));
    E2E("NIN examples embedded", new[] { "NIN_ST", "DMU_Mit_NIN", "NIN_Shukuchi" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));

    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    object Rules(string file) => Prop<object>(Load(File.ReadAllText(Path.Combine(examples, file)), Path.Combine(examples, file)), "Set");
    List<object> RuleList(object set) => ((IEnumerable)Prop<object>(set, "Rules")).Cast<object>().ToList();
    object R(List<object> rs, string name) => rs.First(r => Prop<string>(r, "Name") == name);
    int At(List<object> rs, string name) => rs.FindIndex(r => Prop<string>(r, "Name") == name);
    var st = RuleList(Rules("NIN_ST.json"));
    var stSet = Rules("NIN_ST.json");
    E2E("NIN_ST: level 100 only, replaces Spinning Edge", Prop<string>(stSet, "WhenSource").Contains("level >= 100") && ((HashSet<uint>)Prop<object>(stSet, "Replaces")).SetEquals([2240u]));
    // Mudras: the combo mudras and Ninjutsu are returned without the ready check (as Wrath's own code does), Ninjutsu through
    // the game's hook; the charged Ten keeps its check (it needs a charge).
    uint[] comboMudras = [18805, 18806, 18807];
    var unchecked_ = st.Where(r => comboMudras.Contains(Prop<uint>(r, "ActionId")) || Prop<uint>(r, "ActionId") == 2260 || Prop<uint>(r, "ActionId") is >= 18873 and <= 18881).ToList();
    E2E("NIN_ST: combo mudras, Ninjutsu and Ten Chi Jin's Ninjutsu skip the ready check", unchecked_.Count >= 12 && unchecked_.All(r => !Prop<bool>(r, "CheckReady")),
        string.Join(", ", unchecked_.Where(r => Prop<bool>(r, "CheckReady")).Select(r => Prop<string>(r, "Name"))));
    E2E("NIN_ST: every Ninjutsu press goes through the hook", st.Where(r => Prop<uint>(r, "ActionId") == 2260).All(r => Prop<bool>(r, "Hook")) && st.Count(r => Prop<uint>(r, "ActionId") == 2260) >= 2);
    E2E("NIN_ST: a charged Ten keeps the ready check", st.Where(r => Prop<uint>(r, "ActionId") == 2259).All(r => Prop<bool>(r, "CheckReady")) && st.Count(r => Prop<uint>(r, "ActionId") == 2259) >= 4);
    // The waits for the Mudra status come before every rule that could press a mudra or an ability (a second Ten is a Rabbit Medium).
    var firstWait = At(st, "Mudra pressed, status not shown yet");
    var lastGuard = At(st, "Ninjutsu");
    var firstAbility = st.FindIndex(r => Prop<bool>(r, "Weave"));
    E2E("NIN_ST: the lag waits and the Ninjutsu in progress come before any ability and any mudra start",
        firstWait > 0 && lastGuard > firstWait && firstAbility > lastGuard && At(st, "Raiton: Ten") > lastGuard && At(st, "Suiton: Ten") > lastGuard && At(st, "Hyosho Ranryu: Ten") > lastGuard
        && Prop<uint>(R(st, "Mudra pressed, status not shown yet"), "ActionId") == 1000004 && Prop<string>(R(st, "Mudra pressed, status not shown yet"), "WhenSource") == "firstMudraLag",
        $"{firstWait} {lastGuard} {firstAbility}");
    var stDefs = ((IEnumerable)Prop<object>(stSet, "Defines")).Cast<object>().ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
    E2E("NIN_ST: firstMudraLag watches Ten and both Kassatsu starters; inMudra drops once a Ninjutsu went out",
        stDefs["firstMudraLag"].Contains("optLagGuard") && stDefs["firstMudraLag"].Contains("justUsed(Ten, 0.45)") && stDefs["firstMudraLag"].Contains("justUsed(TenCombo, 0.45)")
        && stDefs["firstMudraLag"].Contains("justUsed(ChiCombo, 0.45)") && stDefs["inMudra"] == "buff(Mudra) && !jutsuJustCast", stDefs["firstMudraLag"]);
    // Nothing but its own Ninjutsu while Ten Chi Jin is up, and never started while moving.
    E2E("NIN_ST: Ten Chi Jin's three, then Wait; started only standing still",
        At(st, "Ten Chi Jin: Fuma Shuriken") < At(st, "Ten Chi Jin (nothing else)") && At(st, "Ten Chi Jin (nothing else)") < firstWait
        && Prop<uint>(R(st, "Ten Chi Jin (nothing else)"), "ActionId") == 1000004 && Prop<string>(R(st, "Ten Chi Jin"), "WhenSource").Contains("!moving && stoodStill >= 0.3"));
    // Dashes: Forked Raiju only under its option (off by default; 2026-12-13, the user asked for the option), Shukuchi never.
    var forked = st.Where(r => Prop<uint>(r, "ActionId") == 25777).ToList();
    E2E("NIN_ST: Forked Raiju only under optForkedRaiju (default 0: off), Shukuchi never", forked.Count == 3 && forked.All(r => Prop<string>(r, "WhenSource").StartsWith("optForkedRaiju"))
        && st.All(r => Prop<uint>(r, "ActionId") != 2262) && stDefs["optForkedRaiju"] == "0" && stDefs["raijuReach"] == "inMelee || optForkedRaiju == 2 && distance <= 20"
        && Prop<string>(R(st, "Forked Raiju (gap closer; option)"), "WhenSource").Contains("optForkedRaiju == 2") && Prop<string>(R(st, "Forked Raiju (gap closer; option)"), "WhenSource").Contains("!inMelee && distance <= 20")
        && At(st, "Forked Raiju (option)") == At(st, "Fleeting Raiju") - 1 && At(st, "Forked Raiju (Kunai's Bane; option)") == At(st, "Fleeting Raiju (Kunai's Bane)") - 1,
        string.Join(" | ", forked.Select(r => Prop<string>(r, "Name"))));
    E2E("NIN_ST: raidwide Shade Shift and Feint stand down in zone 1363",
        Prop<string>(R(st, "Shade Shift into a raidwide"), "WhenSource").Contains("!dmu") && Prop<string>(R(st, "Feint into a raidwide"), "WhenSource").Contains("!dmu"));
    // 2026-12-14 (the user's first live pulls, scripts/nin_audit.py): the finisher follows where the player stands while
    // Kazematoi leaves a choice; True North only when the finisher is the next weaponskill; a broken pre-pull mudra is cast
    // out as Rabbit Medium while there is time to make the Suiton again; defensives never between a mudra and its Ninjutsu.
    E2E("NIN_ST: the finisher follows the positional with 1 to 3 Kazematoi; True North waits for the finisher",
        stDefs["aeolianNext"] == "!retain && kaze >= 1 && (kaze >= 4 || dying || if(posFree, aeolianBurst, rear))" && stDefs["posFree"].Contains("rear == flank") && stDefs["posFree"].Contains("buff(TrueNorth)")
        && Prop<string>(R(st, "True North"), "WhenSource") == "optTrueNorth && hasTarget && finisherNext && wrongSide && !buff(TrueNorth)"
        && stDefs["finisherNext"].Contains("combo(GustSlash)") && stDefs["finisherNext"].Contains("raiju == 0") && stDefs["finisherNext"].Contains("!kassStart") && stDefs["finisherNext"].Contains("!kunaiThisWeave")
        && Prop<string>(R(st, "Raiton: Ten"), "WhenSource").EndsWith("raitonStart") && Prop<string>(R(st, "Suiton: Ten"), "WhenSource").EndsWith("suitonStart")
        && Prop<string>(R(st, "Hyosho Ranryu: Ten"), "WhenSource").EndsWith("kassStart") && Prop<string>(R(st, "Phantom Kamaitachi"), "WhenSource") == "hasTarget && pkNow",
        stDefs["aeolianNext"]);
    {
        var rab = R(st, "Pre-pull: Rabbit Medium out of the way (the mudras were broken)");
        E2E("NIN_ST: a broken pre-pull mudra goes out as Rabbit Medium (the game's hook says so) with 3.2 s left, before the hold",
            Prop<uint>(rab, "ActionId") == 2260 && Prop<bool>(rab, "Hook") && !Prop<bool>(rab, "CheckReady")
            && Prop<string>(rab, "WhenSource") == "prepull && buff(Mudra) && hook(Ninjutsu) == id(Rabbit) && countdown > 3.2"
            && At(st, "Pre-pull: Rabbit Medium out of the way (the mudras were broken)") == At(st, "Pre-pull: hold") - 1, Prop<string>(rab, "WhenSource"));
        var defensives = new[] { "Shade Shift into a raidwide", "Feint into a raidwide", "Second Wind", "Bloodbath" };
        E2E("NIN_ST: defensive abilities stand aside during a mudra", defensives.All(n => Prop<string>(R(st, n), "WhenSource").EndsWith("!mudraBusy"))
            && stDefs["mudraBusy"] == "buff(Mudra) || mudraPressed");
        // A mudra pressed within 0.9 s with no Ninjutsu since, and no Mudra status this instant (lag, or a blink as its value
        // changes): Wait, ahead of every ability. All six mudra ids are watched (the M3S pull: Feint 0.4 s after Chi).
        var blink = R(st, "Mudra pressed, status not showing");
        E2E("NIN_ST: a mudra pressed in the last 0.9 s holds everything while its status isn't showing",
            Prop<uint>(blink, "ActionId") == 1000004 && Prop<string>(blink, "WhenSource") == "optLagGuard && !buff(Mudra) && mudraPressed"
            && At(st, "Mudra pressed, status not showing") == firstWait + 1 && At(st, "Mudra pressed, status not showing") < firstAbility
            && new[] { "Ten", "Chi", "Jin", "TenCombo", "ChiCombo", "JinCombo" }.All(n => stDefs["mudraPressed"].Contains($"justUsed({n}, 0.9)"))
            && stDefs["mudraPressed"].StartsWith("!jutsuCast1") && stDefs["jutsuCast1"].Contains("justUsed(Raiton, 1)") && stDefs["jutsuCast1"].Contains("justUsed(Rabbit, 1)"),
            stDefs["mudraPressed"]);
    }
    // 2026-12-14, second audit (8 Dancing Mad pulls): a weaponskill came due out of melee range at both Gravitas puddle drops
    // (8.6-11.4 s and 26.9-29.9 s after the second Graven Image starts) in every pull, and an opener that began out of range
    // made a Raiton on the way in (Kunai's Bane at 9.3 s).
    E2E("NIN_ST: a mudra charge and Phantom Kamaitachi kept for the Gravitas drops (optGravitas, on by default)",
        stDefs["optGravitas"] == "1" && stDefs["gi2"] == "dmu && castsSeen(GravenImage) == 2"
        && stDefs["gravReserve"].Contains("castsSeen(LightOfJudgment) == 1 && castsSeen(GravenImage) < 2 && sinceCast(LightOfJudgment) > 12") && stDefs["gravReserve"].Contains("gi2 && sinceCast(GravenImage) < 8.2")
        && stDefs["gravPkHold"] == "optGravitas && gi2 && sinceCast(GravenImage) < 30.5" && stDefs["pkKeep"].StartsWith("gravPkHold || ")
        && stDefs["raitonStart"].Contains("!(gravReserve && mudras < 2)") && stDefs["pkNow"].Contains("!pkKeep"), stDefs["gravReserve"]);
    // 2026-12-14 (user: "Why am I wasting a GCD on Throwing Knife in the ... opener?"): Kefka walks in from 10 y north and is
    // 0.2-9 y out of melee range when the first GCD comes up; the press now waits for him (up to 2.5 s), ahead of the dagger.
    E2E("NIN_ST: the opener waits for melee range (2.5 s at most) instead of throwing a dagger",
        At(st, "Opening: wait for melee range (no Throwing Dagger)") == At(st, "Throwing Dagger (out of melee)") - 1 && stDefs["openWait"] == "2.5"
        && Prop<uint>(R(st, "Opening: wait for melee range (no Throwing Dagger)"), "ActionId") == 1000004 && !Prop<bool>(R(st, "Opening: wait for melee range (no Throwing Dagger)"), "Weave")
        && Prop<string>(R(st, "Opening: wait for melee range (no Throwing Dagger)"), "WhenSource") == "hasTarget && !inMelee && opening && combatTime < openWait");
    E2E("NIN_ST: opening out of melee: a dagger, no Raiton on the way in, Dokumori after the dagger (in its range), Kunai's Bane after Spinning Edge",
        stDefs["rangeOpen"] == "1" && stDefs["daggerOpen"] == "rangeOpen && justUsed(ThrowingDaggers, 4.8)"
        && stDefs["dokuOpen"].Contains("if(optOpener == 4, combo(SpinningEdge) || combo(GustSlash) || daggerOpen && inRange(Dokumori),")
        && stDefs["kunaiOpen"].Contains("if(optOpener == 4, combo(GustSlash) || daggerOpen && combo(SpinningEdge),")
        && stDefs["raitonStart"].Contains("optUptimeRaiton && !inMelee && !(opening && rangeOpen)"), stDefs["dokuOpen"]);
    // 2026-12-14 (user: "calculate the Dokumori drift with party raid buffs"; scripts/nin_doku_drift.py): Dokumori followed
    // Kunai's Bane's cooldown and slipped with it. With two party raid buffs up it now goes at once (optDokumoriParty).
    E2E("NIN_ST: Dokumori 2.2 s before Kunai's Bane, or at once with two party raid buffs up (optDokumoriParty, on by default)",
        stDefs["optDokumoriParty"] == "1" && stDefs["dokuWith"] == "2" && stDefs["dokuLead"] == "2.2"
        && stDefs["dokuParty"] == "optDokumoriParty && raidBuffs >= dokuWith && kunaiCd < 20"
        && Prop<string>(R(st, "Dokumori"), "WhenSource") == "hasTarget && !dokuHold && if(opening, dokuOpen, shadow && kunaiCd < dokuLead || dokuParty || kunaiHold || dying) && leaveIn > 8",
        Prop<string>(R(st, "Dokumori"), "WhenSource"));
    // 2026-12-14 (user, mid-raid: "WHY ... IS FEINT NOT TRIGGERING FOR ... FORSAKEN?"): the Suiton for the 4:09 Kunai's Bane was
    // made 4.9-5.7 s into the first Forsaken cast in 4 of 4 pulls, over the plan's Feint window (cast +4.9 to +6.7), and the
    // plan stands aside during a mudra. No mudra sequence or Ten Chi Jin starts before a plan Feint window while Feint is ready.
    E2E("NIN_ST: no mudra or Ten Chi Jin is started over a plan Feint window while Feint is ready and none is on the target",
        stDefs["planFeintSoon"].StartsWith("dmu && cd(Feint) < 1 && hasTarget && !debuffAny(Feint) && (enemyCastIn(Forsaken) < 4.8 && castsSeen(Forsaken) <= 2")
        && stDefs["planFeintSoon"].Contains("enemyCastIn(LightOfJudgment) < 5.5") && stDefs["planFeintSoon"].Contains("enemyCastIn(MysteryMagic) < 6 && castsSeen(MysteryMagic) == 1")
        && new[] { "kassStart", "suitonStart", "raitonStart" }.All(d => stDefs[d].StartsWith("!planFeintSoon && "))
        && Prop<string>(R(st, "Ten Chi Jin"), "WhenSource").EndsWith("&& !planFeintSoonTcj && tcjEven") && stDefs["planFeintSoonTcj"].StartsWith("planFeintSoon || dmu && cd(Feint) < 3.5")
        && stDefs["planFeintSoonTcj"].Contains("sinceCast(Trance) >= 14.0") && !stDefs.ContainsKey("planShadeSoon"), stDefs["planFeintSoon"]);
    // 2026-12-14 (user: "I am dumping a lot of resources that can be carried into P2 at the end of P1", then "See that your
    // fix does not take high potency cooldowns out of the 2 minute burst window"): Phase 1 ends on a timer and asks only for
    // under 15%. Carried once Kefka is on course for that: Bunshin, Ninki, Phantom Kamaitachi. NOT Kassatsu (carrying it put
    // Hyosho Ranryu 12-17 s into every later window and out of the 6:00 one), Kunai's Bane or Dream Within a Dream.
    E2E("NIN_ST: the end of Phase 1 carries Bunshin, Ninki and Phantom Kamaitachi only; no burst-window cooldown is moved (optP1Carry)",
        stDefs["optP1Carry"] == "1" && stDefs["p1Last"] == "dmu && castsSeen(MysteryMagic) == 3 && sinceCast(MysteryMagic) < 19"
        && stDefs["p1Carry"] == "optP1Carry && p1Last && hasTarget && targetHp > 0 && targetHp < p1Need + p1Rate * p1LeaveIn" && stDefs["p1Need"] == "15"
        && Prop<string>(R(st, "Bunshin"), "WhenSource").EndsWith("&& !p1Carry && !retain") && stDefs["ninkiCap"].StartsWith("if(p1Carry, 95,") && stDefs["pkNow"].Contains("!inMelee || !p1Carry && (")
        && new[] { "Kunai's Bane", "Dokumori", "Kassatsu", "Ten Chi Jin", "Meisui", "Tenri Jindo", "Dream Within a Dream" }.All(n => !Prop<string>(R(st, n), "WhenSource").Contains("p1Carry"))
        && st.All(r => !Prop<string>(r, "Name").Contains("kept for Phase 2") && !Prop<string>(r, "Name").StartsWith("Hyosho Ranryu for the return"))
        && stDefs["dying"].EndsWith("&& !p1Last"), stDefs["p1Carry"]);
    // 2026-12-31 (user: "Compare the NIN ruleset to what Mio Vanderkam does", then "Prepare to update the ruleset"). The
    // Ninja of the user's own parties never presses the Kunai's Bane that comes back at 3:05 (0 of 22 pulls) and has the
    // 4-minute one 0.6-1.5 s after Dokumori every time; the rules pressed it at 3:04-3:09 and their 4-minute one came 6-9 s
    // after Dokumori in 3 of 21 pulls on that player's movement. optP1KunaiSkip: once Kefka is on course for under 15% it is
    // not pressed and the rest sees it coming back with Dokumori (kunaiIn). Replay, Phase 2 potency: that Ninja's 22 pulls
    // +1.1%, the user's own 48 pulls +0.4% / +1.5%, five top kills +0.7%; Phase 1 -1.0 to -1.7% (past the 15% it asks for);
    // Kunai's Bane after Dokumori in the even windows from 4:00 on: median 2.4 -> 1.4 s, over 6 s in 8 of 46 -> 1 of 47; the
    // plan's Feint and Shade Shift windows (both slots, `plan --sim`) unchanged; no Rabbit Medium in the stress run.
    {
        string W(string n) => Prop<string>(R(st, n), "WhenSource");
        E2E("NIN_ST: the 3-minute Kunai's Bane is kept for the 4-minute burst once Kefka is on course (optP1KunaiSkip)",
            stDefs["optP1KunaiSkip"] == "1" && stDefs["p1LeaveAt"] == "198"
            && stDefs["p1OnCourse"] == "hasTarget && targetHp > 0 && targetHp < p1Need + p1Rate * if(castsSeen(MysteryMagic) >= 3, p1LeaveIn, max(0, p1LeaveAt - combatTime))"
            && stDefs["kunaiSkip"] == "optP1KunaiSkip && p1KunaiTime && !debuff(KunaisBane) && cd(KunaisBane) < 20 && cd(Dokumori) > dokuLead && cd(Dokumori) < 70 && !dokuHold"
            && stDefs["p1KunaiTime"].StartsWith("dmu && (castsSeen(MysteryMagic) == 2 && combatTime > 160 && p1OnCourse || ") && stDefs["p1KunaiTime"].EndsWith("castsSeen(UltimateEmbrace) <= 1 && combatTime < 260)")
            && stDefs["kunaiIn"] == "if(kunaiHold, 999, if(kunaiSkip, max(kunaiCd, dokuCd + dokuLead), kunaiCd))"
            && W("Kunai's Bane").Contains("!kunaiHold && !kunaiSkip && ") && stDefs["kunaiThisWeave"].Contains("!kunaiHold && !kunaiSkip && ")
            && W("Kassatsu").Contains("|| kunaiSkip && kunaiIn > 62 - kassLead || dying") && stDefs["kassStart"].Contains("(spendAll || kunaiSkip && kunaiIn > 20 || ")
            && !W("Dokumori").Contains("kunaiSkip") && !W("Ten Chi Jin").Contains("kunaiSkip")
            && File.ReadAllText(Path.Combine(examples, "NIN_ST.json")).Contains("\"optP1KunaiSkip\": { \"label\": \"Dancing Mad: no Kunai's Bane at the end of Phase 1 (kept for the 4-minute burst)\""),
            stDefs.GetValueOrDefault("kunaiSkip") ?? "");
        // What the rest sees: the skip ends the moment Dokumori is due (its 2.2 s lead) or on the target, and never applies
        // with Kunai's Bane on cooldown, with Dokumori far away, or with the option off.
        double Skip(double kb, double doku, int opt = 1, int time = 1, int up = 0) => Eval("kunaiSkip", new() { ["kunaiSkip"] = stDefs["kunaiSkip"].Replace("!debuff(KunaisBane)", "!kbUp").Replace("cd(KunaisBane)", "kb").Replace("cd(Dokumori)", "doku"),
            ["optP1KunaiSkip"] = $"{opt}", ["p1KunaiTime"] = $"{time}", ["kbUp"] = $"{up}", ["kb"] = $"{kb}", ["doku"] = $"{doku}", ["dokuLead"] = "2.2", ["dokuHold"] = "0" });
        E2E("NIN_ST: the skip holds only a ready Kunai's Bane, only until Dokumori is due",
            Skip(0, 57) == 1 && Skip(15, 60) == 1 && Skip(0, 2.0) == 0 && Skip(0, 0) == 0 && Skip(0, 80) == 0 && Skip(40, 57) == 0
            && Skip(0, 57, opt: 0) == 0 && Skip(0, 57, time: 0) == 0 && Skip(0, 57, up: 1) == 0,
            $"{Skip(0, 57)} {Skip(0, 2.0)} {Skip(40, 57)}");
    }
    // Ten Chi Jin stays on the Dokumori (2-minute) window: after a missed one it waits for the next instead of going a minute
    // later and staying a minute off the party's buffs (RuleSim `bursts`: Ten Chi Jin in a party window 41 of 47 -> 45 of 47).
    E2E("NIN_ST: Ten Chi Jin only in the Dokumori window (tcjEven)",
        stDefs["tcjSync"] == "1" && stDefs["tcjEven"] == "!tcjSync || dokuUp || dokuCd > 62 || dokuHold || dying || kunaiHold");
    // 2026-12-15 (user: "Add an option to sprint at 7 seconds left in the countdown and weave another after Wings ... at the end of
    // P2 at around the same time as the OT in the tank rules"). The Wings weave sits in the 2-minute burst, so it must never take a
    // weave Dokumori, Kassatsu, Kunai's Bane, Ten Chi Jin, Meisui, Tenri Jindo or Dream Within a Dream wants, never land inside a
    // mudra, and in melee range come after the Ninki spenders (ahead of them it cost a Bhavacakra before the kill check).
    {
        var cd = R(st, "Sprint on the countdown (7 s)");
        var far = R(st, "Sprint (Wings of Destruction, out of melee)");
        var near = R(st, "Sprint (Wings of Destruction, end of Phase 2)");
        E2E("NIN_ST: Sprint at 7 s on the countdown ahead of the first mudra, never between mudras (optSprint, on by default)",
            stDefs["optSprint"] == "1" && Prop<uint>(cd, "ActionId") == 3 && Prop<bool>(cd, "CheckReady") && !Prop<bool>(cd, "Weave")
            && Prop<string>(cd, "WhenSource") == "(optSprint == 1 || optSprint == 2) && !inCombat && countdown > 5 && countdown <= 7 && !buff(50) && !buff(Mudra)"
            && At(st, "Sprint on the countdown (7 s)") == At(st, "Pre-pull: Ten") - 1
            && At(st, "Hide (countdown, a mudra charge missing)") < At(st, "Sprint on the countdown (7 s)"), Prop<string>(cd, "WhenSource"));
        E2E("NIN_ST: Sprint for the second Wings of Destruction: woven, outside mudras, clear of Dokumori, Kassatsu and Kunai's Bane",
            Prop<uint>(far, "ActionId") == 3 && Prop<uint>(near, "ActionId") == 3 && Prop<bool>(far, "Weave") && Prop<bool>(near, "Weave")
            && Prop<string>(far, "WhenSource") == "sprintWings && inCombat && !mudraBusy && !inMelee"
            && Prop<string>(near, "WhenSource") == "sprintWings && inCombat && !mudraBusy"
            && stDefs["sprintFrom"] == "6" && stDefs["sprintUntil"] == "4.5"
            && stDefs["sprintWings"] == "(optSprint == 1 || optSprint == 3) && dmu && !buff(50) && (castsSeen(WingsOfDestruction) == 1 && sinceCast(WingsOfDestruction) >= sprintFrom || castsSeen(WingsOfDestruction) == 2 && sinceCast(WingsOfDestruction) < sprintUntil) && (kunaiUp || kunaiCd > if(dokuDue, dokuLead, 0) + 0.7 && (kassUp || cd(Kassatsu) > 0.7 || cd(Kassatsu) < 0.01))",
            stDefs["sprintWings"]);
        E2E("NIN_ST: the Wings Sprint ranks below the burst's weaves; in melee range below the Ninki spenders, out of it above them",
            new[] { "Kunai's Bane", "Dokumori", "Kassatsu", "Ten Chi Jin", "Meisui", "Tenri Jindo", "Dream Within a Dream" }.All(n => At(st, n) < At(st, "Sprint (Wings of Destruction, out of melee)"))
            && At(st, "Sprint (Wings of Destruction, out of melee)") < At(st, "Bhavacakra / Zesho Meppo (Kunai's Bane)")
            && At(st, "Zesho Meppo (Higi running out)") == At(st, "Sprint (Wings of Destruction, end of Phase 2)") - 1);
    }
    // 2026-12-15 (user: "model a 5th opener on the pattern of the most common among the top 5 parses then measure it against the
    // other 4"): ranks 2-4 press Dokumori in the first weave and Kunai's Bane after the first weaponskill. Default stays 4.
    {
        var opener = Opt(Load(File.ReadAllText(Path.Combine(examples, "NIN_ST.json")), Path.Combine(examples, "NIN_ST.json")), "optOpener");
        E2E("NIN_ST: five openers (the fifth: Dokumori in the first weave, Kunai's Bane after Spinning Edge); the default is still the buff rush",
            ((IEnumerable)Prop<object>(opener, "Choices")).Cast<object>().Count() == 5 && Prop<string>(opener, "Value") == "4"
            && stDefs["dokuOpen"].StartsWith("if(optOpener == 5, inRange(Dokumori), if(optOpener == 4,")
            && stDefs["kunaiOpen"].StartsWith("if(optOpener == 5, combo(SpinningEdge) || combo(GustSlash), if(optOpener == 1,")
            && stDefs["pkNow"].Contains("opening && optOpener < 4"), stDefs["kunaiOpen"]);
    }
    // Dancing Mad's timed gaps (RuleSim scripts/dmu_target_gaps.py: 193 pulls).
    E2E("NIN_ST: leave and return times by the boss's casts",
        stDefs["leaveShortIn"].Contains("castsSeen(GravenImage) == 3") && stDefs["leaveShortIn"].Contains("13.3 - sinceCast(GravenImage)") && stDefs["leaveShortIn"].Contains("15.9 - sinceCast(MysteryMagic)")
        && stDefs["leaveLongIn"].Contains("44.8 - sinceCast(LightOfJudgment)") && stDefs["leaveLongIn"].Contains("43.8 - sinceCast(UltimaUpsurge)") && stDefs["leaveLongIn"].Contains("4.9 - sinceCast(UltimaUpsurge)")
        && stDefs["backIn"].Contains("19.6 - sinceCast(GravenImage)") && stDefs["backIn"].Contains("26.8 - sinceCast(MysteryMagic)") && stDefs["backIn"].Contains("55.3 - sinceCast(UltimateEmbrace)")
        && stDefs["backIn"].Contains("36.1 - sinceCast(UltimaUpsurge)") && stDefs["leaveIn"] == "if(optDowntimePrep, min(leaveShortIn, leaveLongIn), 99)");

    // Shukuchi's own button (2026-12-13): a second Ninja mode with no [AutoAction], and a file that places Shukuchi on the
    // target ("enemy") or 20 y behind you ("away(20)", a new target kind).
    {
        const string sm = "NIN_Shukuchi_CustomRules";
        E2E($"{sm} = 10231, [CustomRulesCombo], no AutoAction, replaces Shukuchi, declared after the single-target mode",
            (int)Enum.Parse(presetType, sm) == 10231 && Attr(sm, "CustomRulesCombo") is not null && Attr(sm, "AutoActionAttribute") is null
            && ((IEnumerable<CustomAttributeTypedArgument>)Attr(sm, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).SequenceEqual([2262u])
            && Order(m) < Order(sm) && Order(sm) < Order("NIN_ST_AdvancedMode") && Attr(sm, "ConflictingCombosAttribute") is null);
        E2E($"{sm} combo class and UI name", wrath.GetType($"WrathCombo.CustomRules.{sm}")?.BaseType?.Name == "CustomCombo"
            && !string.IsNullOrEmpty(res.GetString($"{sm}_Name", System.Globalization.CultureInfo.InvariantCulture)));
        var shPath = Path.Combine(examples, "NIN_Shukuchi.json");
        var sh = Load(File.ReadAllText(shPath), shPath);
        var shSet = Prop<object>(sh, "Set");
        var shRules = RuleList(shSet);
        string TargetOf(object r) => Prop<string?>(r, "TargetSource") ?? "";
        // 2026-12-14: a first rule, off by default (optMudraGuard), shuts the button during a mudra or Ten Chi Jin (the user's
        // M3S pulls: a Shukuchi between Chi and the Ninjutsu made a Rabbit Medium).
        var shGuard = shRules[0];
        var shDefs = ((IEnumerable)Prop<object>(shSet, "Defines")).Cast<object>().ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
        shRules = shRules.Skip(1).ToList();
        E2E("NIN_Shukuchi: replaces Shukuchi only, not a layer; onto the target out of melee within 20 y, 20 y back in melee, never during a mudra",
            ((HashSet<uint>)Prop<object>(shSet, "Replaces")).SetEquals([2262u]) && !Prop<bool>(shSet, "Layer") && shRules.Count == 2 && shRules.All(r => Prop<uint>(r, "ActionId") == 2262 && Prop<string>(r, "WhenSource").Contains("!busy"))
            && TargetOf(shRules[0]) == "enemy" && Prop<string>(shRules[0], "WhenSource").Contains("!inMelee && distance <= 20")
            && TargetOf(shRules[1]) == "away(20)" && Prop<string>(shRules[1], "WhenSource").Contains("hasTarget && inMelee"),
            string.Join(" | ", shRules.Select(TargetOf)));
        E2E("NIN_Shukuchi: optMudraGuard (default 0) is a Wait while a mudra or Ten Chi Jin is in progress",
            Prop<uint>(shGuard, "ActionId") == 1000004 && Prop<string>(shGuard, "WhenSource") == "optMudraGuard && busy" && shDefs["optMudraGuard"] == "0"
            && shDefs["busy"].Contains("buff(Mudra)") && shDefs["busy"].Contains("buff(TenChiJin)"), Prop<string>(shGuard, "WhenSource"));
        string Mini(string target) => "{ \"name\": \"t\", \"job\": \"NIN\", \"replaces\": [\"Shukuchi\"], \"rules\": [ { \"name\": \"r\", \"action\": \"Shukuchi\", \"target\": \"" + target + "\", \"when\": \"1\" } ] }";
        List<string> Errs(string target) => Errors(Load(Mini(target), Path.Combine(examples, "mini.json")));
        var okSpec = ((Array)Prop<object>(RuleList(Prop<object>(Load(Mini("away(12.5)"), Path.Combine(examples, "mini.json")), "Set"))[0], "Target")).GetValue(0)!;
        E2E("target away(N): 1 to 30 yalms, no filters", Errs("away(20)").Count == 0 && Prop<object>(okSpec, "Kind").ToString() == "Away" && Prop<float>(okSpec, "Distance") == 12.5f
            && Errs("away(0)").Any(e => e.Contains("away needs")) && Errs("away(31)").Any(e => e.Contains("away needs")) && Errs("away(x)").Any(e => e.Contains("away needs"))
            && Errs("away(20) Mudra").Any(e => e.Contains("away needs")) && Errs("self, away(20)").Count == 0,
            string.Join(" | ", Errs("away(0)").Concat(Errs("away(20) Mudra"))));
    }

    var planPath = Path.Combine(examples, "DMU_Mit_NIN.json");
    var planText = File.ReadAllText(planPath);
    var plan = Load(planText, planPath);
    var planSet = Prop<object>(plan, "Set");
    var planRules = RuleList(planSet);
    E2E("DMU_Mit_NIN: layer, zone 1363, replaces Spinning Edge", Prop<bool>(planSet, "Layer") && Prop<string>(planSet, "WhenSource").Contains("1363")
        && ((HashSet<uint>)Prop<object>(planSet, "Replaces")).SetEquals([2240u]));
    E2E("DMU_Mit_NIN: woven Feint (7549) and Shade Shift (2241), never between mudras or in Ten Chi Jin", planRules.Count == 2
        && Prop<uint>(R(planRules, "Feint (plan)"), "ActionId") == 7549 && Prop<uint>(R(planRules, "Shade Shift (plan)"), "ActionId") == 2241
        && planRules.All(r => Prop<bool>(r, "Weave") && Prop<string>(r, "WhenSource").Contains("!busy")));
    IEnumerable<string> FeintWindows(string file) => File.ReadAllLines(Path.Combine(examples, file)).Select(l => l.Trim())
        .Where(l => l.StartsWith("\"d1") || l.StartsWith("\"d2") || l.StartsWith("\"feintWhen"));
    E2E("DMU_Mit_NIN: Feint windows are DMU_Mit_SAM's", FeintWindows("DMU_Mit_NIN.json").Count() == 21 && FeintWindows("DMU_Mit_NIN.json").SequenceEqual(FeintWindows("DMU_Mit_SAM.json")));
    object Opt(object loaded, string name) => ((IEnumerable)Prop<object>(loaded, "Options")).Cast<object>().First(o => Prop<string>(o, "Name") == name);
    var slot = Opt(plan, "optMeleeSlot");
    E2E("DMU_Mit_NIN options: optMeleeSlot = 0 (Auto) with 3 choices, optShadeShift = 1", Prop<string>(slot, "Value") == "0" && Prop<string>(slot, "Label") == "Melee slot"
        && ((IEnumerable)Prop<object>(slot, "Choices")).Cast<object>().Count() == 3 && Prop<string>(Opt(plan, "optShadeShift"), "Value") == "1");
    var planDefs = ((IEnumerable)Prop<object>(planSet, "Defines")).Cast<object>().ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
    E2E("DMU_Mit_NIN: eight Shade Shift windows; busy covers mudras and Ten Chi Jin",
        planDefs["shadeWhen"].Split("||").Length == 8 && planDefs["busy"].Contains("buff(Mudra)") && planDefs["busy"].Contains("buff(TenChiJin)")
        && new[] { "Ten", "Chi", "Jin", "TenCombo", "ChiCombo", "JinCombo" }.All(n => planDefs["busy"].Contains($"justUsed({n}, 0.9)")),
        planDefs["shadeWhen"]);
}

// ---- Gunbreaker: two modes ----
foreach (var (m, id, aoe, buttons) in new[] { ("GNB_ST_CustomRules", 7030, false, new uint[] { 16137 }), ("GNB_AoE_CustomRules", 7230, true, new uint[] { 16141 }) })
{
    E2E($"{m} = {id}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == id && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction({aoe}, false)", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([aoe, false]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's button", rep.SequenceEqual(buttons), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
}
E2E("GNB Custom Rules modes have no conflicts and run first", Attr("GNB_ST_CustomRules", "ConflictingCombosAttribute") is null && Attr("GNB_AoE_CustomRules", "ConflictingCombosAttribute") is null
                                && !Conflicts("GNB_ST_Simple").Contains("GNB_ST_CustomRules") && !Conflicts("GNB_ST_Advanced").Contains("GNB_ST_CustomRules") && !Conflicts("GNB_AoE_Advanced").Contains("GNB_AoE_CustomRules")
                                && (int)Enum.Parse(presetType, "GNB_ST_CustomRules") > (int)Enum.Parse(presetType, "GNB_ST_Advanced") && (int)Enum.Parse(presetType, "GNB_AoE_CustomRules") > (int)Enum.Parse(presetType, "GNB_AoE_Advanced"));
E2E("UI order: GNB Custom Rules between Simple and Advanced", Order("GNB_AoE_Simple") < Order("GNB_ST_CustomRules") && Order("GNB_AoE_CustomRules") < Order("GNB_ST_Advanced"));
var gnbGauge = Prop<IReadOnlyList<string>>(symbolsType.GetMethod("For")!.Invoke(null, ["GNB"])!, "GaugeFields");
E2E("GNB gauge fields", new[] { "Ammo", "AmmoComboStep", "MaxTimerDuration" }.All(gnbGauge.Contains), string.Join(", ", gnbGauge));
E2E("GNB examples embedded", new[] { "GNB_ST", "GNB_AoE", "DMU_Mit_GNB" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));
{
    // DMU_Mit_GNB.json (2026-10-23): the sheet's Reprisal and Heart of Light (its Party Mit and GNB/DRK rows), Great Nebula,
    // Rampart, Camouflage and Heart of Corundum on the busters, Heart of Corundum on the other tank. Upgraded actions go
    // through "hook" as Wrath does (OriginalHook(Nebula), OriginalHook(HeartOfStone)): an alias id fails after the upgrade.
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    object Rules(string file) => Prop<object>(Load(File.ReadAllText(Path.Combine(examples, file)), Path.Combine(examples, file)), "Set");
    List<object> RuleList(object set) => ((IEnumerable)Prop<object>(set, "Rules")).Cast<object>().ToList();
    object R(List<object> rs, string name) => rs.First(r => Prop<string>(r, "Name") == name);
    bool Hooked(List<object> rs, string name, uint baseId) => Prop<bool>(R(rs, name), "Hook") && Prop<uint>(R(rs, name), "ActionId") == baseId;
    string Src(object r) => Prop<string>(r, "WhenSource");
    uint Id(object r) => Prop<uint>(r, "ActionId");
    var planPath = Path.Combine(examples, "DMU_Mit_GNB.json");
    var planText = File.ReadAllText(planPath);
    var plan = Load(planText, planPath);
    E2E("DMU_Mit_GNB compiles", Errors(plan).Count == 0, string.Join(" | ", Errors(plan)));
    var planSet = Prop<object>(plan, "Set");
    var planRules = RuleList(planSet);
    E2E("DMU_Mit_GNB: layer, zone 1363, replaces Keen Edge + Demon Slice", Prop<bool>(planSet, "Layer") && Prop<string>(planSet, "WhenSource").Contains("1363")
        && ((HashSet<uint>)Prop<object>(planSet, "Replaces")).SetEquals([16137u, 16141u]));
    E2E("DMU_Mit_GNB: the sheet's Heart of Light (16160) and Reprisal (7535)", Id(R(planRules, "Heart of Light (plan)")) == 16160 && Id(R(planRules, "Reprisal (plan)")) == 7535
        && Id(R(planRules, "Heart of Light (Phase 5, before Kefka is targetable)")) == 16160);
    E2E("DMU_Mit_GNB: Great Nebula through Nebula's hook, Heart of Corundum through Heart of Stone's, on the other tank with target tank",
        Hooked(planRules, "Great Nebula (buster)", 16148) && Hooked(planRules, "Great Nebula (buster, one)", 16148) && Hooked(planRules, "Heart of Corundum (buster)", 16161)
        && Hooked(planRules, "Heart of Corundum (other tank's buster)", 16161)
        && R(planRules, "Heart of Corundum (other tank's buster)").GetType().GetProperty("TargetSource")!.GetValue(R(planRules, "Heart of Corundum (other tank's buster)"))?.ToString() == "tank");
    E2E("DMU_Mit_GNB: every Nebula / Heart of Stone rule hooks; no alias ids (Great Nebula 36935, Heart of Corundum 25758)",
        planRules.Where(r => Id(r) is 16148 or 16161).All(r => Prop<bool>(r, "Hook")) && !planRules.Any(r => Id(r) is 36935 or 25758));
    E2E("DMU_Mit_GNB: Rampart (7531) and Camouflage (16140) on the busters", planRules.Count(r => Id(r) == 7531) == 2 && planRules.Count(r => Id(r) == 16140) == 2);
    var holLast = "Heart of Light (plan, last chance)";
    E2E("DMU_Mit_GNB: all woven except the OT's Phase 5 Heart of Light (no target, downtime), its last-chance Heart of Light and the pull's Release Royal Guard",
        planRules.Where(r => Prop<string>(r, "Name") is not ("Heart of Light (Phase 5, before Kefka is targetable)" or "Heart of Light (plan, last chance)" or "Sprint (Wings of Destruction bait, last chance)"
            or "Release Royal Guard (OT, until Revolting Ruin III #1)")).All(r => Prop<bool>(r, "Weave"))
        && Src(R(planRules, "Heart of Light (Phase 5, before Kefka is targetable)")).Contains("!hasTarget") && Src(R(planRules, "Heart of Light (Phase 5, before Kefka is targetable)")).Contains("ot") && Src(R(planRules, "Heart of Light (Phase 5, before Kefka is targetable)")).Contains("optP5EarlyHol")
        && Src(R(planRules, holLast)) == "optSheetMit && ot && otHolLate" && Id(R(planRules, holLast)) == 16160);
    // The user (2026-11-01): as OT, Heart of Light follows the Dancer's Shield Samba (same 15 s, same 90 s cooldown):
    // DMU_Mit_DNC's ten windows, and its last-chance press outside a weave window (s2 at once: no dance to wait for).
    Dictionary<string, string> Defines(string file) => ((IEnumerable)Prop<object>(Rules(file), "Defines")).Cast<object>()
        .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
    var gd = Defines("DMU_Mit_GNB.json");
    var dd = Defines("DMU_Mit_DNC.json");
    var s8 = dd["s8"].Split(" || ", 2);
    E2E("DMU_Mit_GNB: the OT's Heart of Light windows are DMU_Mit_DNC's Shield Samba windows s1-s10",
        Enumerable.Range(1, 10).Where(k => k is not (3 or 8)).All(k => gd[$"otHol{k}"] == dd[$"s{k}"])
        // 2026-11-15 (user: "Heart of Light appears to be going out too late in P2"): Forsaken's window is earlier than the
        // Dancer's 5.4-6.3 s (whose Heart of Light landed on the hit), for Forsaken alone.
        && gd["otHol3"] == "castsSeen(Forsaken) == 1 && sinceCast(Forsaken) >= 3.0 && sinceCast(Forsaken) < 5.6"
        && gd["otP5OpenHol"] == s8[0] && gd["otHol8"] == "otP5OpenHol || " + s8[1]
        && gd["otHol"] == string.Join(" || ", Enumerable.Range(1, 10).Select(k => $"otHol{k}")) && dd["sambaWhen"] == string.Join(" || ", Enumerable.Range(1, 10).Select(k => $"s{k}")),
        string.Join(", ", Enumerable.Range(1, 10).Where(k => k != 8 && gd.GetValueOrDefault($"otHol{k}") != dd[$"s{k}"]).Select(k => $"otHol{k}")));
    // 2026-11-15 (user: tankbuster mitigation aligned and invulnerabilities right for the slot; 16 top FFLogs clears, RuleSim
    // scripts/dmu_tank_mits.py): Superbolide's Phase 3/5 set by the other tank's job (a Paladin takes the fifth Thunder III
    // and second Orchestra, a Dark Knight the third and first, otherwise by slot); Thunder III #3/#5 (one tank, invulnerable)
    // out of the other mitigation; Rampart and Camouflage together on #2 and #6; Heart of Corundum on Ultimate Embrace #2,
    // not Wings #2. The Paladin plan: Hallowed Ground on its busters by slot, then Thunder III #5 and Orchestra #2.
    {
        double SetA(int opt, int ot, int pld, int drk) => Eval("bolideSetA", new()
        {
            ["bolideSetA"] = gd["bolideSetA"].Replace("partyJob(PLD)", "pld").Replace("partyJob(DRK)", "drk"),
            ["optBolideSet"] = $"{opt}", ["ot"] = $"{ot}", ["pld"] = $"{pld}", ["drk"] = $"{drk}"
        });
        E2E("DMU_Mit_GNB: Superbolide's Phase 3/5 set A beside a Paladin, B beside a Dark Knight, else A as MT and B as OT; the option overrides",
            SetA(0, 1, 1, 0) == 1 && SetA(0, 0, 1, 0) == 1 && SetA(0, 0, 0, 1) == 0 && SetA(0, 1, 0, 1) == 0 && SetA(0, 0, 0, 0) == 1 && SetA(0, 1, 0, 0) == 0
            && SetA(1, 1, 0, 1) == 1 && SetA(2, 0, 1, 0) == 0 && gd["optBolideSet"] == "0"
            && gd["bolideWhen"].Contains("castsSeen(ThunderIII) == if(bolideSetA, 3, 5)") && gd["bolideWhen"].Contains("castsSeen(MaddeningOrchestra) == if(bolideSetA, 1, 2)"),
            $"{SetA(0, 1, 1, 0)} {SetA(0, 0, 0, 1)} {SetA(0, 1, 0, 0)}");
        E2E("DMU_Mit_GNB: Thunder III #3/#5 get no other mitigation; Rampart and Camouflage on #2 and #6; Heart of Corundum not on Wings #2; Aurora on the MT for Revolting Ruin III #1 as OT",
            gd["thunderSet"] == "castsSeen(ThunderIII) == 2 || castsSeen(ThunderIII) == 4 || castsSeen(ThunderIII) == 6" && gd["thunderMit"].StartsWith("thunderSet && ")
            && gd["twentyBig"].EndsWith("|| thunderPair || thunderPre20 || hd1Pre") && !gd.ContainsKey("wings2")
            // 2026-11-15 ("No Mercy drift in P1"): as OT, Rampart and Camouflage 4 s before Hyperdrive #1's Light of Judgment
            // (9.0-9.1 s after the second Mystery Magic), so the stack doesn't take Bloodfest's and No Mercy's slots.
            && gd["hd1Pre"] == "ot && castsSeen(MysteryMagic) == 2 && castsSeen(LightOfJudgment) == 0 && sinceCast(MysteryMagic) >= 5.0" && !gd["hocWhen"].Contains("Wings") && gd["hocWhen"].Contains("thunderSet && sinceCast(ThunderIII) >= if(thFirst, 1.4, 4.3)")
            && Id(R(planRules, "Aurora (other tank's Revolting Ruin III)")) == 16151 && Src(R(planRules, "Aurora (other tank's Revolting Ruin III)")).Contains("rr3a && ot"));
        var pd = Defines("DMU_Mit_PLD.json");
        var prs = RuleList(Rules("DMU_Mit_PLD.json"));
        // 2026-11-15 (user: "I need sprint to get to my Wings bait location at the end of P2"): Sprint (action 3) from the first
        // Wings +8.0 s, woven, and at once in the second Wings' first second; not while Sprint (status 50) is up.
        E2E("DMU_Mit_GNB: Sprint for the Wings of Destruction bait (optWingsSprint, on): woven from the first Wings +8 s, at once as the second starts",
            gd["optWingsSprint"] == "1" && Id(R(planRules, "Sprint (Wings of Destruction bait)")) == 3 && Prop<bool>(R(planRules, "Sprint (Wings of Destruction bait)"), "Weave")
            && Src(R(planRules, "Sprint (Wings of Destruction bait)")) == "wingsSprint && !slotHold" && Id(R(planRules, "Sprint (Wings of Destruction bait, last chance)")) == 3
            && !Prop<bool>(R(planRules, "Sprint (Wings of Destruction bait, last chance)"), "Weave")
            && Src(R(planRules, "Sprint (Wings of Destruction bait, last chance)")) == "wingsSprint && castsSeen(WingsOfDestruction) == 2"
            && gd["wingsSprint"].Contains("castsSeen(WingsOfDestruction) == 1 && sinceCast(WingsOfDestruction) >= 8.0") && gd["wingsSprint"].EndsWith("&& !buff(50)")
            && planRules.IndexOf(R(planRules, "Sprint (Wings of Destruction bait)")) < planRules.IndexOf(R(planRules, "Great Nebula (buster)")));
        // 2026-11-24 (user: "Royal Guard is disabled when OT mits is enabled, and activate it before the first Revolting Ruin in
        // P1"; scripts/dmu_tank_stance.py): as OT, Release Royal Guard at once (not woven: before the opener's first weaponskill,
        // leaving Bloodfest's and No Mercy's slots) until 8.5 s in, then Royal Guard woven before Revolting Ruin III #1's cast
        // (10.5-10.7 s), or in its bar's first 4 s; as MT neither.
        string Stance(string name, int ot, int rr3, double rr3T, double ct, int opt = 1) => Eval(name, new()
        {
            [name] = gd[name].Replace("castsSeen(RevoltingRuinIII)", "rr3").Replace("sinceCast(RevoltingRuinIII)", "rr3T").Replace("combatTime", "ct"),
            ["optOtStance"] = $"{opt}", ["ot"] = $"{ot}", ["rr3"] = $"{rr3}", ["rr3T"] = $"{rr3T}", ["ct"] = $"{ct}"
        }) == 1 ? "1" : "0";
        string Win(int ot, int rr3, double rr3T, double ct, int opt = 1) => Stance("stanceOff", ot, rr3, rr3T, ct, opt) + Stance("stanceOn", ot, rr3, rr3T, ct, opt);
        var rgOff = R(planRules, "Release Royal Guard (OT, until Revolting Ruin III #1)");
        var rgOn = R(planRules, "Royal Guard (OT, before Revolting Ruin III #1)");
        E2E("DMU_Mit_GNB: Royal Guard as OT (optOtStance, on): released at once until 8.5 s, back on woven from 8.5 s to Revolting Ruin III #1's bar +4 s; nothing as MT",
            gd["optOtStance"] == "1" && Id(rgOff) == 16142 && Prop<bool>(rgOff, "Hook") && !Prop<bool>(rgOff, "Weave") && Src(rgOff) == "stanceOff && buff(RoyalGuard)"
            && Id(rgOn) == 16142 && Prop<bool>(rgOn, "Weave") && Src(rgOn) == "stanceOn && !buff(RoyalGuard)" && planRules.IndexOf(rgOff) == 1 && planRules.IndexOf(rgOn) == 2
            && Win(1, 0, 999, 0.5) == "10" && Win(1, 0, 999, 8.4) == "10" && Win(1, 0, 999, 8.5) == "01" && Win(1, 0, 999, 10.4) == "01"
            && Win(1, 1, 1.2, 11.8) == "01" && Win(1, 1, 4.0, 14.6) == "00" && Win(1, 2, 1.0, 120) == "00"
            && Win(0, 0, 999, 0.5) == "00" && Win(0, 0, 999, 9) == "00" && Win(1, 0, 999, 0.5, opt: 0) == "00" && Win(1, 0, 999, 9, opt: 0) == "00",
            $"{Win(1, 0, 999, 0.5)} {Win(1, 0, 999, 8.5)} {Win(1, 1, 1.2, 11.8)} {Win(0, 0, 999, 9)}");
        // 2026-11-24 (user: "Add an option for WAR MT who takes the first Ultimate Embrace in P2 by themself with Holmgang, so the
        // OT doesn't need to stack mits"): with optUe1Holmgang, as OT beside a Warrior, Ultimate Embrace #1 leaves the big-buster
        // windows (Great Nebula, Rampart, Camouflage, Aurora) and Heart of Corundum's; #2 and the MT's stack are unchanged.
        string Ue(int opt, int ot, int war) => Eval("ue1Solo", new()
        {
            ["ue1Solo"] = gd["ue1Solo"].Replace("partyJob(WAR)", "war"), ["optUe1Holmgang"] = $"{opt}", ["ot"] = $"{ot}", ["war"] = $"{war}"
        }) == 1 ? "solo" : "stack";
        double UeCast(int solo, int ueSeen) => Eval("ueCastMine", new()
        {
            ["ueCastMine"] = gd["ueCastMine"].Replace("castsSeen(UltimateEmbrace)", "ueSeen"), ["ueCast"] = "1", ["ue1Solo"] = $"{solo}", ["ueSeen"] = $"{ueSeen}"
        });
        E2E("DMU_Mit_GNB: Ultimate Embrace #1 alone for a Warrior MT (optUe1Holmgang, off): as OT beside a Warrior none of the stack; #2 unchanged",
            gd["optUe1Holmgang"] == "0" && Ue(1, 1, 1) == "solo" && Ue(0, 1, 1) == "stack" && Ue(1, 0, 1) == "stack" && Ue(1, 1, 0) == "stack"
            && gd["ue1Stack"] == "ue1Win && !ue1Solo" && gd["bigWin"].Contains("|| ue1Stack ||") && gd["nebulaBig"].Contains("|| ue1Stack ||")
            && !System.Text.RegularExpressions.Regex.IsMatch(gd["bigWin"] + gd["nebulaBig"] + gd["twentyBig"] + gd["auroraWin"] + gd["hocWhen"], @"\bue1Win\b|\bueCast\b")
            && gd["hocWhen"].Contains("|| ueCastMine ||") && UeCast(1, 1) == 0 && UeCast(1, 2) == 1 && UeCast(0, 1) == 1,
            $"{Ue(1, 1, 1)} {UeCast(1, 1)} {UeCast(1, 2)}");
        // On by default since 2026-11-28 (user: "Make sure the MT positions have mitigations properly configured"): as MT,
        // Hyperdrive #2's three hits are 85-90% of HP each and nothing else is spent on them.
        E2E("DMU_Mit_PLD: Hallowed Ground (optHallowedGround, on by default) first: Hyperdrive #2 as MT, Revolting Ruin III #2 as OT, Thunder III #5 and Orchestra #2 in either slot",
            pd["optHallowedGround"] == "1" && Prop<string>(prs[0], "Name") == "Hallowed Ground (invulnerability busters)" && Src(prs[0]) == "hgWhen && noHg" && Id(prs[0]) == 30
            && pd["hgWhen"].Contains("hdMine && castsSeen(LightOfJudgment) == 2") && pd["hgWhen"].Contains("ot && castsSeen(RevoltingRuinIII) == 2")
            && pd["hgWhen"].Contains("castsSeen(ThunderIII) == 5") && pd["hgWhen"].Contains("castsSeen(MaddeningOrchestra) == 2"));
        E2E("DMU_Mit_PLD: Thunder III #3/#5 get no other mitigation; Bulwark on Wings #2 in either slot; Holy Sheltron on Ultimate Embrace #2, not Wings #2",
            pd["thunderMit"].StartsWith("thunderSet && ") && pd["bulwarkWhen"].Contains("castsSeen(WingsOfDestruction) == 2 && sinceCast(WingsOfDestruction) >= 1.2")
            && !pd["sheltronWhen"].Contains("Wings") && pd["sheltronWhen"].Contains("thunderSet && sinceCast(ThunderIII) >= if(thFirst, 1.4, 4.4)"));
    }
    // The user (2026-11-01): No Mercy is held with Bloodfest at the end of Phase 1 under optP1BurstHoldHp, and (held, or
    // back after Phase 1's forced end at 198 s) until Phase 2's first 2-minute window, Forsaken + 13 s; meanwhile the
    // rotation counts down to that release. Same defines in both files.
    var holdNames = new[] { "p2Window", "p2Wait", "nmHold", "nmRelease", "nmCd", "dmuAlign", "dmuWin", "alignWait" };
    var gst = Defines("GNB_ST.json");
    var gaoe = Defines("GNB_AoE.json");
    E2E("GNB_ST / GNB_AoE: the same No Mercy hold defines", holdNames.All(n => gst[n] == gaoe[n]), string.Join(", ", holdNames.Where(n => gst.GetValueOrDefault(n) != gaoe.GetValueOrDefault(n))));
    foreach (var f in new[] { "GNB_ST.json", "GNB_AoE.json" })
    {
        var rs = RuleList(Rules(f));
        E2E($"{f}: No Mercy waits while nmHold (p1Ending || p2Wait || alignWait); Bloodfest keys on the held countdown", Src(R(rs, "No Mercy")) == "nmNow"
            && Defines(f)["nmNow"].Contains("&& !nmHold &&") && Defines(f)["nmHold"] == "p1Ending || p2Wait || alignWait" && Src(R(rs, "Bloodfest")) == "bfNow"
            && Defines(f)["bfNow"].Contains("nmCd <= gcd + 1.0") && Defines(f)["p2Wait"].Contains("zone == 1363"));
        // 2026-11-14 (user: "Align No Mercy with raid buffs ... while in DMU"): in Dancing Mad a due Bloodfest or No Mercy takes
        // the weave slot before a Continuation, which still clips in before it would be lost.
        E2E($"{f}: in Dancing Mad, Bloodfest and No Mercy weave before a Continuation", Src(rs.First(r => Prop<string>(r, "Name").StartsWith("Continuation"))).Contains("(canWeave && !burstFirst || remainingGcd < 0.7)")
            && Defines(f)["burstFirst"] == "dmuAlign && canWeave && (bfNow && ready(Bloodfest) || nmNow && ready(NoMercy))" && Defines(f)["optDmuAlign"] == "1");
    }
    // A truth table of the held countdown: the builtins it reads become plain values.
    string Sub(string s) => s.Replace("cd(NoMercy)", "cdNm").Replace("castsSeen(Forsaken)", "fs").Replace("sinceCast(Forsaken)", "fsT")
        .Replace("castsSeen(MysteryMagic)", "mm").Replace("sinceCast(MysteryMagic)", "mmT").Replace("castsSeen(UltimateEmbrace)", "ue")
        .Replace("sinceCast(UltimateEmbrace)", "ueT").Replace("combatTime", "ct").Replace("zone == 1363", "dmu");
    // nmHpHold (optNoMercyHoldHp, 2026-11-03) is off here; its own check is with the other target-HP holds.
    var holdEnv = new Dictionary<string, string> { ["optP1BurstHoldHp"] = "20", ["dmu"] = "1", ["nmHpHold"] = "0", ["mm"] = "0", ["mmT"] = "999", ["ue"] = "0", ["ueT"] = "999" };
    foreach (var n in holdNames) holdEnv[n] = Sub(gst[n]);
    // The Dancing Mad raid-window hold is off here (its own truth table below).
    holdEnv["alignWait"] = "0";
    holdEnv["dmuWin"] = "999";
    holdEnv["dmuAlign"] = "0";
    double NmIn(double ct, double cdNm, int p1, int fs, double fsT) => Eval("nmCd", new(holdEnv) { ["ct"] = $"{ct}", ["cdNm"] = $"{cdNm}", ["p1Ending"] = $"{p1}", ["fs"] = $"{fs}", ["fsT"] = $"{fsT}" });
    double Held(double ct, double cdNm, int p1, int fs, double fsT) => Eval("nmHold", new(holdEnv) { ["ct"] = $"{ct}", ["cdNm"] = $"{cdNm}", ["p1Ending"] = $"{p1}", ["fs"] = $"{fs}", ["fsT"] = $"{fsT}" });
    E2E("GNB_ST: No Mercy held at 3:09 under the set % and at Phase 2's start, released at Forsaken + 13 s; not held at 3:07 over it",
        Held(189, 0, 1, 0, 0) == 1 && Math.Abs(NmIn(189, 0, 1, 0, 0) - 52.8) < 0.01 && Held(208, 0, 0, 0, 0) == 1 && Math.Abs(NmIn(208, 0, 0, 0, 0) - 33.8) < 0.01
        && Math.Abs(NmIn(235, 0, 0, 1, 9.5) - 3.5) < 0.01 && Held(242, 0, 0, 1, 13.1) == 0 && NmIn(242, 0, 0, 1, 13.1) == 0
        && Held(187, 0, 0, 0, 0) == 0 && NmIn(187, 0, 0, 0, 0) == 0 && Held(150, 37, 0, 0, 0) == 0 && NmIn(150, 37, 0, 0, 0) == 37
        && Held(400, 20, 0, 3, 5) == 0,
        $"{NmIn(189, 0, 1, 0, 0)} {NmIn(208, 0, 0, 0, 0)} {NmIn(235, 0, 0, 1, 9.5)} {NmIn(242, 0, 0, 1, 13.1)}");
    // 2026-11-14 (user: "No Mercy isn't firing in P2 when it's held after P1"): in the four Phase 2 pulls that night No Mercy
    // went 210-229 s in, as Phase 2's Kefka became targetable, not at Forsaken + 13 s. combatTime restarts when your own
    // in-combat flag drops (between the Phase 1 Kefka leaving and the Phase 2 one arriving, or while dead), so the hold is
    // also keyed on the fight's casts (the history follows the party's combat): after Phase 1's third Mystery Magic, or once
    // Phase 2's Ultimate Embrace is cast, it holds until the window, counted from those casts; and the end-of-Phase-1 hold
    // never applies once Ultimate Embrace is seen.
    {
        Dictionary<string, string> E(double ct, double cdNm, int mm = 0, double mmT = 999, int ue = 0, double ueT = 999, int fs = 0, double fsT = 999) =>
            new(holdEnv) { ["ct"] = $"{ct}", ["cdNm"] = $"{cdNm}", ["p1Ending"] = "0", ["mm"] = $"{mm}", ["mmT"] = $"{mmT}", ["ue"] = $"{ue}", ["ueT"] = $"{ueT}", ["fs"] = $"{fs}", ["fsT"] = $"{fsT}" };
        E2E("GNB_ST: No Mercy held through Phase 2's start even if combatTime restarted, released at Forsaken + 13 s",
            Eval("nmHold", E(2, 0, mm: 3, mmT: 28.6, ue: 1, ueT: 0.8)) == 1 && Math.Abs(Eval("nmCd", E(2, 0, mm: 3, mmT: 28.6, ue: 1, ueT: 0.8)) - 25.4) < 0.01
            && Eval("nmHold", E(1, 0, mm: 3, mmT: 27)) == 1 && Math.Abs(Eval("nmCd", E(1, 0, mm: 3, mmT: 27)) - 33.0) < 0.01
            && Eval("nmHold", E(16, 0, mm: 3, mmT: 43, ue: 1, ueT: 14, fs: 1, fsT: 0.8)) == 1 && Math.Abs(Eval("nmCd", E(16, 0, mm: 3, mmT: 43, ue: 1, ueT: 14, fs: 1, fsT: 0.8)) - 12.2) < 0.01
            && Eval("nmHold", E(30, 0, mm: 3, mmT: 57, ue: 1, ueT: 27, fs: 1, fsT: 13.2)) == 0
            && Eval("nmHold", E(190, 0, mm: 3, mmT: 8)) == 0 && Eval("nmHold", E(190, 9, mm: 3, mmT: 8)) == 1
            && gst["p1Ending"].Contains("&& castsSeen(UltimateEmbrace) == 0 &&") && gaoe["p1Ending"] == gst["p1Ending"],
            $"{Eval("nmCd", E(2, 0, mm: 3, mmT: 28.6, ue: 1, ueT: 0.8))} {Eval("nmCd", E(1, 0, mm: 3, mmT: 27))} {Eval("nmCd", E(16, 0, mm: 3, mmT: 43, ue: 1, ueT: 14, fs: 1, fsT: 0.8))}");
    }
    // The Dancing Mad raid windows (optDmuAlign): a No Mercy back within 9 s of the next one's 90th percentile waits until a raid
    // buff is up or that time passes; the countdown reads the window's median (2 s earlier). Phase 1: 123.7 s; Phase 2: first
    // Forsaken +14.7 s and +138.9 s; Phase 3: first Definition of Insanity +64.3 s and +187 s; none from Phase 4.
    {
        string Sub2(string s) => s.Replace("castsSeen(KefkaSays)", "ks").Replace("castsSeen(Forsaken)", "fs").Replace("firstCast(Forsaken)", "ff")
            .Replace("castsSeen(UltimateEmbrace)", "ue").Replace("sinceCast(UltimateEmbrace)", "ueT")
            .Replace("castsSeen(DefinitionOfInsanity)", "doi").Replace("firstCast(DefinitionOfInsanity)", "fd").Replace("combatTime", "ct")
            .Replace("zone == 1363", "dmu").Replace("cd(NoMercy)", "cdNm").Replace("inCombat", "1");
        Dictionary<string, string> Env(double ct, int buffs, int fs = 0, double ff = 999, int doi = 0, double fd = 999, int ks = 0, int dmu = 1, int ue = 0, double ueT = 999) => new()
        {
            ["dmuAlign"] = Sub2(gst["dmuAlign"]), ["dmuWin"] = Sub2(gst["dmuWin"]), ["alignWait"] = Sub2(gst["alignWait"]),
            ["optDmuAlign"] = "1", ["dmu"] = $"{dmu}", ["raidBuffs"] = $"{buffs}", ["ct"] = $"{ct}", ["fs"] = $"{fs}", ["ff"] = $"{ff}",
            ["doi"] = $"{doi}", ["fd"] = $"{fd}", ["ks"] = $"{ks}", ["ue"] = $"{ue}", ["ueT"] = $"{ueT}", ["cdNm"] = "0", ["p1Ending"] = "0", ["p2Wait"] = "0", ["nmHpHold"] = "0", ["nmRelease"] = "0",
        };
        double Wait(Dictionary<string, string> e) => Eval("alignWait", e);
        double NmCd(Dictionary<string, string> e) => Eval(Sub2(gst["nmCd"]), e);
        E2E("GNB_ST: in Dancing Mad, No Mercy waits up to 9 s for the party's raid buffs, released by a buff or the window's 90th percentile",
            Wait(Env(117, 0)) == 1 && Math.Abs(NmCd(Env(117, 0)) - 4.7) < 0.01 && Wait(Env(117, 1)) == 0 && NmCd(Env(117, 1)) == 0
            && Wait(Env(124, 0)) == 0 && Wait(Env(110, 0)) == 0 && Wait(Env(117, 0, dmu: 0)) == 0
            && Wait(Env(240, 0, fs: 1, ff: 8)) == 1 && Wait(Env(260, 0, fs: 1, ff: 15)) == 0 && Wait(Env(360, 0, fs: 1, ff: 132)) == 1
            && Wait(Env(700, 0, fs: 1, ff: 470, doi: 1, fd: 58)) == 1 && Wait(Env(820, 0, fs: 1, ff: 590, doi: 1, fd: 180)) == 1
            && Wait(Env(900, 0, fs: 1, ff: 670, doi: 1, fd: 260)) == 0 && Wait(Env(1000, 0, fs: 1, ff: 770, doi: 1, fd: 360, ks: 1)) == 0
            && Wait(Env(3, 0, ue: 1, ueT: 20)) == 1 && Wait(Env(3, 0, ue: 1, ueT: 10)) == 0,
            $"{Wait(Env(117, 0))} {NmCd(Env(117, 0))} {Wait(Env(240, 0, fs: 1, ff: 8))} {Wait(Env(700, 0, fs: 1, ff: 470, doi: 1, fd: 58))}");
    }
    E2E("GNB_ST: a No Mercy held under optNoMercyHoldHp reads as far off (999)", NmIn(150, 0, 0, 0, 0) == 0
        && Eval("nmCd", new(holdEnv) { ["ct"] = "150", ["cdNm"] = "0", ["p1Ending"] = "0", ["fs"] = "0", ["fsT"] = "0", ["nmHpHold"] = "1" }) == 999);
    // The standard opener (2026-11-05, user: "add the standard opener as optional"; Icy Veins 7.4 / Wrath's Normal opener):
    // off by default; No Mercy after Brutal Shell whatever optOpenerEarlyNoMercy says, no Burst Strike before it, and in its
    // window Gnashing Fang, Double Down, Sonic Break, then the Gnashing Fang combo; the second charge after the window.
    {
        var gr = RuleList(Rules("GNB_ST.json"));
        int Ix(string n) => gr.FindIndex(r => Prop<string>(r, "Name") == n);
        var ok = gst["nmOpenerOk"].Replace("justUsed(BrutalShell, 2.6)", "jb").Replace("combatTime", "ct");
        bool NmOk(int std, int early, double ct, int jb) => Eval(ok, new() { ["optStandardOpener"] = $"{std}", ["optOpenerEarlyNoMercy"] = $"{early}", ["ct"] = $"{ct}", ["jb"] = $"{jb}" }) == 1;
        E2E("GNB_ST: the standard opener is an option, off by default; No Mercy after Brutal Shell with it, whatever the early No Mercy option",
            gst["optStandardOpener"] == "0" && !NmOk(1, 1, 1, 0) && NmOk(1, 1, 4.5, 1) && NmOk(0, 1, 1, 0) && !NmOk(0, 0, 1, 0) && NmOk(1, 1, 13, 0));
        E2E("GNB_ST: standard opener window order: Gnashing Fang, Double Down, Sonic Break, the Gnashing Fang combo; no Burst Strike before No Mercy",
            Ix("Gnashing Fang (standard opener: first in No Mercy)") >= 0 && Ix("Gnashing Fang (standard opener: first in No Mercy)") < Ix("Double Down")
            && Ix("Double Down") < Ix("Sonic Break (standard opener: after Double Down)") && Ix("Sonic Break (standard opener: after Double Down)") < Ix("Savage Claw / Wicked Talon")
            && Src(R(gr, "Gnashing Fang (standard opener: first in No Mercy)")).Contains("stdOpen && nmUp && gfReady && carts >= 3")
            && Src(R(gr, "Sonic Break (standard opener: after Double Down)")).Contains("stdOpen && nmUp && canBreak && gfCombo && carts == 0")
            && Src(R(gr, "Burst Strike before No Mercy")).StartsWith("!stdOpen && ")
            && Src(R(gr, "Gnashing Fang (standard opener: after the window)")).StartsWith("stdOpen && !nmUp && gfReady && cd(NoMercy) > 30")
            && Ix("Gnashing Fang (standard opener: after the window)") < Ix("Solid Barrel") && gst["stdOpen"] == "optStandardOpener && inCombat && combatTime < 40");
        // 2026-11-15 (user: "Why is sonic break going out so late during the 1 minute burst?"): at 2.50 Sonic Break opens the
        // No Mercy window (the top 12 Gunbreakers' clears: first in 137 of 228 windows) instead of going 8th at +18.7-19.4 s,
        // where it slipped out of the window; the standard opener keeps its own order, a faster GCD the late rule.
        E2E("GNB_ST: Sonic Break first in No Mercy at 2.50 (before Double Down and the combos), not in the standard opener",
            Ix("Sonic Break (first in No Mercy)") > Ix("Gnashing Fang (standard opener: first in No Mercy)") && Ix("Sonic Break (first in No Mercy)") < Ix("Double Down")
            && Src(R(gr, "Sonic Break (first in No Mercy)")) == "!stdOpen && !fast && nmUp && canBreak && hasTarget && inMelee"
            && Ix("Sonic Break") > Ix("Gnashing Fang (in No Mercy)"));
    }

    // ---- Per-cooldown "Hold ... under target HP %" options (the user, 2026-11-03): off (0) by default, any fight ----
    // Each: the option (labelled, default 0), its hold define, the rules that must wait on it, and defines that must
    // read it (what waited on the cooldown carries on).
    (string File, string Opt, string Hold, (string Rule, string Has)[] Rules, (string Define, string Has)[] Defs)[] hpHolds =
    [
        // PLD_ST's fofCd also counts down a Dancing Mad hold (2026-11-26, optDmuAlign) after the HP holds' 999.
        ("PLD_ST.json", "optFoFHoldHp", "fofHpHold", [("Fight or Flight", "!fofHpHold"), ("Imperator", "cd(FightOrFlight) > 50")], [("fofCd", "if(fofHpHold || holdBurst, 999, ")]),
        ("PLD_AoE.json", "optFoFHoldHp", "fofHpHold", [("Fight or Flight", "!fofHpHold"), ("Imperator", "cd(FightOrFlight) > 50")], [("fofCd", "if(fofHpHold || holdBurst, 999, cd(FightOrFlight))")]),
        ("GNB_ST.json", "optNoMercyHoldHp", "nmHpHold", [("No Mercy", "nmNow"), ("Bloodfest", "bfNow")], [("nmCd", "if(nmHpHold, 999,"), ("nmNow", "!nmHpHold"), ("bfNow", "!nmHpHold")]),
        ("GNB_AoE.json", "optNoMercyHoldHp", "nmHpHold", [("No Mercy", "nmNow"), ("Bloodfest", "bfNow")], [("nmCd", "if(nmHpHold, 999,"), ("nmNow", "!nmHpHold"), ("bfNow", "!nmHpHold")]),
        ("RDM_ST.json", "optEmboldenHoldHp", "embHpHold", [("Embolden", "!embHpHold"), ("Manafication (between combos)", "cdE <= 5 && !embHpHold")], [("startCombo", "holdBurst || embHpHold")]),
        ("RDM_ST.json", "optManaficationHoldHp", "manaHpHold", [("Manafication (between combos)", "!manaHpHold")], [("noFree", "manaHpHold || cd(Manafication) > cdE")]),
        ("RDM_AoE.json", "optEmboldenHoldHp", "embHpHold", [("Embolden", "!embHpHold"), ("Manafication (between combos)", "cdE <= 5 && !embHpHold")], []),
        ("RDM_AoE.json", "optManaficationHoldHp", "manaHpHold", [("Manafication (between combos)", "!manaHpHold")], []),
        ("DNC_ST.json", "optTechHoldHp", "techHpHold", [("Technical Step", "!holdTech")], [("holdTech", "techHpHold")]),
        ("DNC_ST.json", "optDevilmentHoldHp", "devHpHold", [("Devilment", "!devHpHold"), ("Hold the weave for Devilment", "!devHpHold")], []),
        ("DNC_ST.json", "optFlourishHoldHp", "flHpHold", [("Flourish", "!flHpHold")], []),
        ("DNC_AoE.json", "optTechHoldHp", "techHpHold", [("Technical Step", "!holdTech")], [("holdTech", "techHpHold")]),
        ("DNC_AoE.json", "optDevilmentHoldHp", "devHpHold", [("Devilment", "!devHpHold"), ("Hold the weave for Devilment", "!devHpHold")], []),
        ("DNC_AoE.json", "optFlourishHoldHp", "flHpHold", [("Flourish", "!flHpHold")], []),
        ("WHM_ST_DPS.json", "optPomHoldHp", "pomHpHold", [("Presence of Mind", "!pomHpHold")], []),
        ("RPR_ST.json", "optArcaneCircleHoldHp", "acHpHold", [("Arcane Circle", "!acHpHold")], [("acCd", "if(acHpHold, 999, cd(ArcaneCircle))"), ("shroudWanted", "acHpHold")]),
        ("RPR_ST.json", "optEnshroudHoldHp", "enHpHold", [("Enshroud", "(host || shroudWanted && !p1Ending && !enHpHold")], []),
        ("RPR_AoE.json", "optArcaneCircleHoldHp", "acHpHold", [("Arcane Circle", "!acHpHold")], [("acCd", "if(acHpHold, 999, cd(ArcaneCircle))"), ("shroudWanted", "acHpHold")]),
        ("RPR_AoE.json", "optEnshroudHoldHp", "enHpHold", [("Enshroud", "(host || shroudWanted && !p1Ending && !enHpHold")], []),
        ("WAR_ST.json", "optInnerReleaseHoldHp", "irHpHold", [("Inner Release", "!irHpHold")], [("irSoon", "!irHpHold")]),
        ("WAR_AoE.json", "optInnerReleaseHoldHp", "irHpHold", [("Inner Release", "!irHpHold")], []),
        ("AST_ST_DPS.json", "optDivinationHoldHp", "divHpHold", [("Lightspeed (burst)", "!holdDiv")], [("holdDiv", "holdBurst || divHpHold"), ("divNow", "!holdDiv"), ("lsSpendable", "|| holdDiv)")]),
        ("AST_AoE_DPS.json", "optDivinationHoldHp", "divHpHold", [("Lightspeed (burst)", "!holdDiv")], [("holdDiv", "holdBurst || divHpHold"), ("divNow", "!holdDiv"), ("lsSpendable", "|| holdDiv)")]),
    ];
    foreach (var h in hpHolds)
    {
        var d = Defines(h.File);
        var rs = RuleList(Rules(h.File));
        var text = File.ReadAllText(Path.Combine(examples, h.File));
        var holdSrc = d.GetValueOrDefault(h.Hold) ?? "";
        // Gunbreaker's (No Mercy and Bloodfest) holds on trash only, as holdBurst (the user, 2026-11-03); the rest in any fight.
        var trash = h.File.StartsWith("GNB_");
        var want = trash ? $"{h.Opt} > 0 && hasTarget && !boss && !bossEncounter && targetHp < {h.Opt}" : $"{h.Opt} > 0 && hasTarget && targetHp < {h.Opt}";
        double HoldAt(int opt, int hasT, double hp, int boss = 0, int bossEnc = 0) =>
            Eval(holdSrc.Replace("hasTarget", "ht").Replace("targetHp", "thp").Replace("bossEncounter", "be").Replace("!boss ", "!bs "),
                new() { [h.Opt] = $"{opt}", ["ht"] = $"{hasT}", ["thp"] = $"{hp}", ["bs"] = $"{boss}", ["be"] = $"{bossEnc}" });
        var bossesOk = trash ? HoldAt(20, 1, 15, boss: 1) == 0 && HoldAt(20, 1, 15, bossEnc: 1) == 0 : HoldAt(20, 1, 15, boss: 1, bossEnc: 1) == 1;
        var missing = h.Rules.Where(x => rs.All(r => Prop<string>(r, "Name") != x.Rule) || !Src(R(rs, x.Rule)).Contains(x.Has)).Select(x => x.Rule)
            .Concat(h.Defs.Where(x => !d.GetValueOrDefault(x.Define, "").Contains(x.Has)).Select(x => x.Define)).ToList();
        E2E($"{h.File}: {h.Opt} (default 0, labelled) holds via {h.Hold} under the target's HP % with a target{(trash ? ", on trash only" : ", bosses included")}; off at 0",
            d.GetValueOrDefault(h.Opt) == "0" && text.Contains($"\"{h.Opt}\": {{ \"label\": \"Hold ") && holdSrc == want && bossesOk
            && HoldAt(20, 1, 15) == 1 && HoldAt(20, 1, 25) == 0 && HoldAt(20, 0, 0) == 0 && HoldAt(0, 1, 5) == 0 && missing.Count == 0,
            string.Join(", ", missing));
    }

    // A value option at 0 or 1 showed as a checkbox, with no way to type a % (the user, 2026-11-03): every option whose
    // label reads as a value (an HP %, seconds, a minute, a count) and whose file value is 0 or 1 says "number": true.
    var valueLabel = new System.Text.RegularExpressions.Regex(@"%|\(s\)|at minute|needed|kept for movement");
    var unmarked = new List<string>();
    var marked = 0;
    foreach (var f in Directory.GetFiles(examples, "*.json"))
    {
        var loaded = Load(File.ReadAllText(f), f);
        foreach (var o in ((IEnumerable?)loaded.GetType().GetProperty("Options")!.GetValue(loaded))?.Cast<object>() ?? [])
        {
            var number = Prop<bool>(o, "Number");
            if (number) marked++;
            if (Prop<string>(o, "FileValue") is "0" or "1" && valueLabel.IsMatch(Prop<string>(o, "Label")) && !number)
                unmarked.Add($"{Path.GetFileName(f)}: {Prop<string>(o, "Name")}");
        }
    }
    // 45 since 2026-11-17: the three healer plans' optAccFirstLine (1 or 2) went with the Accretions' line order. 47 since
    // 2026-11-19: Sage's optTankShieldSting (0-3) in SGE_ST_DPS.json and its mirror in DMU_Mit_SGE.json. 49 since 2026-11-27:
    // the Astrologian's optOpenerCardDelay (s) in AST_ST_DPS.json and AST_AoE_DPS.json. 50 since 2026-11-29: DNC_ST.json's optFeatherWindow (s), now 0 by default.
    // 53 since 2026-12-13: NIN_ST.json's optDokumoriHoldHp, optKunaiHoldHp and optHoldKamaitachi (s).
    E2E("value options at 0 or 1 are \"number\" (a text field in the settings, not a checkbox)", unmarked.Count == 0 && marked == 79,   // 79 with the Astrologian optTopUpHurt and optTopUpOneHp in two files and the plan's optMicroHurt (2026-12-30); 74 with the Dancer optEspritOvercap, 73 with the Dancer optFeatherBurstHold and optTechWait, 71 with optRetainP1Hp in eleven files (2026-12-29); 60 with the White Mage optTopUpHurt and optTopUpOneHp (2026-12-28); 58 with the Astrologian optInvulnLead and optTankRecoverHp in two files (2026-12-23); 54 with SAM_Lv100_SlowMAL's optMeikyoMoveWait (2026-12-21)
       
        $"{marked} marked; {string.Join(", ", unmarked)}");

    // The trash burst hold in every job's DPS files (the user, 2026-11-03: "Apply the hold 2min burst for trash to all
    // rulesets"; Paladin and Warrior got it then, for Fight or Flight and Inner Release). Sage has no burst cooldown; the
    // heal files and the Dancing Mad plans press none.
    var burstFiles = Directory.GetFiles(examples, "*.json").Select(Path.GetFileName).Where(n => n is not null
        && System.Text.RegularExpressions.Regex.IsMatch(n, @"^(AST_(ST|AoE)_DPS|DNC_(ST|AoE)|GNB_(ST|AoE)|PLD_(ST|AoE)|RDM_(ST|AoE)|RPR_(ST|AoE)|SAM_\w+|WAR_(ST|AoE)|WHM_ST_DPS)\.json$")).Cast<string>().ToList();
    var noTrash = burstFiles.Where(n =>
    {
        var d = Defines(n);
        var text = File.ReadAllText(Path.Combine(examples, n));
        return !(d.GetValueOrDefault("optBurstTrashHp") is { } v && double.TryParse(v, out var pct) && pct > 0 && text.Contains("\"optBurstTrashHp\": { \"label\": \"Hold ")
            && d.GetValueOrDefault("holdBurst", "").Contains("!boss && !bossEncounter") && d.GetValueOrDefault("holdBurst", "").Contains("< optBurstTrashHp"));
    }).ToList();
    var pldWar = new[] { ("PLD_ST.json", "Fight or Flight"), ("PLD_AoE.json", "Fight or Flight"), ("WAR_ST.json", "Inner Release"), ("WAR_AoE.json", "Inner Release") };
    E2E("every job's DPS files hold the burst on trash (optBurstTrashHp, labelled, on by default); Paladin's and Warrior's burst rules wait on it",
        burstFiles.Count == 17 && noTrash.Count == 0 && pldWar.All(p => Src(R(RuleList(Rules(p.Item1)), p.Item2)).Contains("!holdBurst"))
        && Defines("PLD_ST.json")["fofCd"].Contains("holdBurst") && Defines("WAR_ST.json")["irSoon"].Contains("!holdBurst"),
        $"{burstFiles.Count} files; missing: {string.Join(", ", noTrash)}");
    E2E("DMU_Mit_GNB: the OT's last-chance Heart of Light is the Dancer's sambaLate (s2 whole), before the woven plan rule",
        gd["otHolLate"].Replace("otHol", "s").Replace("s3 && sinceCast(Forsaken) >= 4.8", "s3 && sinceCast(Forsaken) >= 5.8") == dd["sambaLate"].Replace("s2 && cd(TechnicalStep) < 1", "s2")
        && gd["otHolLate"].Contains("otHol3 && sinceCast(Forsaken) >= 4.8")
        && planRules.IndexOf(R(planRules, holLast)) == planRules.IndexOf(R(planRules, "Heart of Light (plan)")) - 1
        && gd["holWhen"] == "optSheetMit && if(ot, otHol, mtHol)", gd.GetValueOrDefault("otHolLate") ?? "");
    E2E("DMU_Mit_GNB: no healing in the Accretions (Great Nebula, Heart of Corundum, Aurora)", planRules.Where(r => Id(r) is 16148 or 16161 or 16151).All(r => Src(r).Contains("!noHeal"))
        && planText.Contains("partyWith(1604)"));
    E2E("DMU_Mit_GNB: buster mitigation waits while Superbolide is up", planRules.Where(r => Id(r) is 16148 or 7531 or 16140 || Prop<string>(r, "Name") == "Heart of Corundum (buster)").All(r => Src(r).Contains("noBolide"))
        && planText.Contains("\"noBolide\": \"!buff(Superbolide)\""));
    var manual = new uint[] { 7533, 7537 }; // Provoke, Shirk
    E2E("GNB files never press Provoke or Shirk",
        new[] { "GNB_ST.json", "GNB_AoE.json", "DMU_Mit_GNB.json" }.All(f => RuleList(Rules(f)).All(r => !manual.Contains(Id(r)))));
    // The user's request (2026-10-23): Aurora last in the big-buster stack; Superbolide optional, off by default.
    E2E("GNB_ST / GNB_AoE never press Superbolide or Aurora", new[] { "GNB_ST.json", "GNB_AoE.json" }.All(f => RuleList(Rules(f)).All(r => Id(r) is not (16152 or 16151))));
    // Your own Aurora (the other tank's, for Revolting Ruin III #1 as OT, is checked with the 2026-11-15 changes).
    var aurora = R(planRules, "Aurora (big busters, last)");
    E2E("DMU_Mit_GNB: Aurora last in the stack (after Heart of Corundum and the sheet's presses, once the stack is in), on you",
        planRules.IndexOf(aurora) > planRules.IndexOf(R(planRules, "Heart of Corundum (buster)")) && planRules.IndexOf(aurora) > planRules.IndexOf(R(planRules, "Heart of Light (plan)"))
        && planRules.IndexOf(aurora) > planRules.IndexOf(R(planRules, "Reprisal (plan)")) && Src(aurora).Contains("stackDone") && Src(aurora).Contains("bigMit")
        && aurora.GetType().GetProperty("TargetSource")!.GetValue(aurora)?.ToString() == "self");
    var bolide = planRules.Single(r => Id(r) == 16152);
    E2E("DMU_Mit_GNB: Superbolide only with optSuperbolide (default 1 since 2026-11-28), first rule", planRules.IndexOf(bolide) == 0 && Src(bolide).Contains("bolideWhen")
        && planText.Contains("\"optSuperbolide\": \"1\"") && planText.Contains("\"bolideWhen\": \"optSuperbolide &&"));
    object Opt(object loaded, string name) => ((IEnumerable)Prop<object>(loaded, "Options")).Cast<object>().First(o => Prop<string>(o, "Name") == name);
    var slot = Opt(plan, "optTankSlot");
    E2E("DMU_Mit_GNB option optTankSlot = 0 (Auto: the BossMod party role, MT if none), labelled, 3 choices", Prop<string>(slot, "Value") == "0" && Prop<string>(slot, "Label") == "Tank slot"
        && ((IEnumerable)Prop<object>(slot, "Choices")).Cast<object>().Count() == 3);
    var boss = Opt(plan, "optP3Boss");
    E2E("DMU_Mit_GNB option optP3Boss = 0 (by tank slot), 3 choices", Prop<string>(boss, "Value") == "0" && ((IEnumerable)Prop<object>(boss, "Choices")).Cast<object>().Count() == 3);
    var withOptions = engine.GetMethod("CompileWithOptions", BindingFlags.NonPublic | BindingFlags.Static)!;
    var ot = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optTankSlot"] = "2" }])!;
    E2E("DMU_Mit_GNB compiles with optTankSlot = 2 (OT)", Errors(ot).Count == 0 && Prop<string>(Opt(ot, "optTankSlot"), "Value") == "2", string.Join(" | ", Errors(ot)));
    var ex = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optTankSlot"] = "1", ["optP3Boss"] = "2", ["optStackBigBusters"] = "0", ["optCoTankHoC"] = "0", ["optP5EarlyHol"] = "0" }])!;
    E2E("DMU_Mit_GNB compiles with optP3Boss = 2, optStackBigBusters = 0, optCoTankHoC = 0, optP5EarlyHol = 0", Errors(ex).Count == 0 && Prop<string>(Opt(ex, "optP3Boss"), "Value") == "2", string.Join(" | ", Errors(ex)));
    var opts = ((IEnumerable)Prop<object>(plan, "Options")).Cast<object>().ToList();
    foreach (var slotValue in new[] { "1", "2" })
    {
        var sb = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optTankSlot"] = slotValue, ["optSuperbolide"] = "1" }])!;
        E2E($"DMU_Mit_GNB compiles with optSuperbolide = 1, optTankSlot = {slotValue}", Errors(sb).Count == 0, string.Join(" | ", Errors(sb)));
    }
    // 12 since 2026-11-24: optOtStance (Royal Guard as OT) and optUe1Holmgang (Ultimate Embrace #1 alone for a Warrior MT).
    // 13 since 2026-11-28: optMtStance (Royal Guard on as MT).
    E2E("DMU_Mit_GNB.json: every option labelled with help", opts.Count == 13 && opts.All(o => !string.IsNullOrEmpty(Prop<string>(o, "Help")) && Prop<string>(o, "Label") != Prop<string>(o, "Name")),
        string.Join(", ", opts.Select(o => Prop<string>(o, "Name"))));
}

// ---- Paladin: two modes ----
foreach (var (m, id, aoe, buttons) in new[] { ("PLD_ST_CustomRules", 11030, false, new uint[] { 9 }), ("PLD_AoE_CustomRules", 11230, true, new uint[] { 7381 }) })
{
    E2E($"{m} = {id}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == id && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction({aoe}, false)", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([aoe, false]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's button", rep.SequenceEqual(buttons), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
}
E2E("PLD Custom Rules modes have no conflicts and run first", Attr("PLD_ST_CustomRules", "ConflictingCombosAttribute") is null && Attr("PLD_AoE_CustomRules", "ConflictingCombosAttribute") is null
                                && !Conflicts("PLD_ST_SimpleMode").Contains("PLD_ST_CustomRules") && !Conflicts("PLD_ST_AdvancedMode").Contains("PLD_ST_CustomRules") && !Conflicts("PLD_AoE_AdvancedMode").Contains("PLD_AoE_CustomRules")
                                && (int)Enum.Parse(presetType, "PLD_ST_CustomRules") > (int)Enum.Parse(presetType, "PLD_ST_AdvancedMode") && (int)Enum.Parse(presetType, "PLD_AoE_CustomRules") > (int)Enum.Parse(presetType, "PLD_AoE_AdvancedMode")
                                && (int)Enum.Parse(presetType, "PLD_ST_CustomRules") > (int)Enum.Parse(presetType, "PLD_ST_SimpleMode") && (int)Enum.Parse(presetType, "PLD_AoE_CustomRules") > (int)Enum.Parse(presetType, "PLD_AoE_SimpleMode"));
E2E("UI order: PLD Custom Rules between Simple and Advanced", Order("PLD_AoE_SimpleMode") < Order("PLD_ST_CustomRules") && Order("PLD_AoE_CustomRules") < Order("PLD_ST_AdvancedMode"));
var pldGauge = Prop<IReadOnlyList<string>>(symbolsType.GetMethod("For")!.Invoke(null, ["PLD"])!, "GaugeFields");
E2E("PLD gauge fields", pldGauge.Contains("OathGauge"), string.Join(", ", pldGauge));
E2E("PLD examples embedded", new[] { "PLD_ST", "PLD_AoE", "DMU_Mit_PLD" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));
{
    // Upgraded actions: the rules must follow the game's upgrade (Sheltron -> Holy Sheltron, Sentinel -> Guardian,
    // Confiteor -> the Blades, Atonement -> Supplication/Sepulchre) through "hook", or name the upgraded action itself.
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    object Rules(string file) => Prop<object>(Load(File.ReadAllText(Path.Combine(examples, file)), Path.Combine(examples, file)), "Set");
    List<object> RuleList(object set) => ((IEnumerable)Prop<object>(set, "Rules")).Cast<object>().ToList();
    var st = Rules("PLD_ST.json");
    var stRules = RuleList(st);
    object R(List<object> rs, string name) => rs.First(r => Prop<string>(r, "Name") == name);
    E2E("PLD_ST: Imperator / Blade of Honor / Expiacion / Royal Authority are the level 100 ids", Prop<uint>(R(stRules, "Imperator"), "ActionId") == 36921 && Prop<uint>(R(stRules, "Blade of Honor"), "ActionId") == 36922
        && Prop<uint>(R(stRules, "Expiacion"), "ActionId") == 25747 && Prop<uint>(R(stRules, "Royal Authority"), "ActionId") == 3539);
    E2E("PLD_ST: Holy Sheltron, Confiteor combo and the Atonement chain follow the game's upgrade (hook)",
        Prop<bool>(R(stRules, "Holy Sheltron (Oath full)"), "Hook") && Prop<uint>(R(stRules, "Holy Sheltron (Oath full)"), "ActionId") == 3542
        && Prop<bool>(R(stRules, "Confiteor combo"), "Hook") && Prop<bool>(R(stRules, "Sepulchre (Fight or Flight)"), "Hook"));
    E2E("PLD_ST: Intervention targets the boss's target", R(stRules, "Intervention (Oath full, co-tank)").GetType().GetProperty("TargetSource")!.GetValue(R(stRules, "Intervention (Oath full, co-tank)"))?.ToString() == "targetsTarget");
    // The standard opener (2026-11-05, user: "Add the standard opener as optional"; Icy Veins 7.55 / Wrath's Standard):
    // off by default; Fight or Flight after Royal Authority whatever optOpenerEarlyFoF says, and no opener wait on the
    // Confiteor combo (the two-minute raid-buff wait stays).
    {
        var pd = ((IEnumerable)Prop<object>(st, "Defines")).Cast<object>()
            .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
        var fofOk = pd["fofOpenerOk"].Replace("justUsed(RoyalAuthority, 2.6)", "jr");
        bool FofOk(int std, int early, double ct, int jr, int dmu = 0, int buffs = 0) => Eval(fofOk, new() { ["optStandardOpener"] = $"{std}", ["optOpenerEarlyFoF"] = $"{early}", ["combatTime"] = $"{ct}", ["jr"] = $"{jr}", ["dmuAlign"] = $"{dmu}", ["raidBuffs"] = $"{buffs}" }) == 1;
        bool Hold(int std, double ct, double raidIn) => Eval(pd["holdConf"], new()
        {
            ["optConfInRaidBuffs"] = "1", ["optStandardOpener"] = $"{std}", ["fofUp"] = "1", ["inMelee"] = "1", ["raidBuffs"] = "0", ["combatTime"] = $"{ct}",
            ["raidIn"] = $"{raidIn}", ["fofRoom"] = "19", ["confLeft"] = "4", ["goring"] = "1", ["gcd"] = "2.5",
        }) == 1;
        E2E("PLD_ST: the standard opener is an option, off by default; Fight or Flight after Royal Authority with it, whatever the early option",
            pd["optStandardOpener"] == "0" && !FofOk(1, 1, 2, 0) && FofOk(1, 1, 7, 1) && FofOk(0, 1, 2, 0) && !FofOk(0, 0, 2, 0) && FofOk(1, 1, 13, 0));
        E2E("PLD_ST: standard opener: the Confiteor combo goes at once in the opener; the two-minute raid-buff wait stays",
            Hold(0, 7, 0) && !Hold(1, 7, 0) && Hold(1, 125, 3) && Hold(0, 125, 3));
        // 2026-11-26 (user: "Fix the fight or flight timing so it aligns with the party's 2minute raid buff windows"): in
        // Dancing Mad (optDmuAlign, on) the opener's Fight or Flight goes once a raid buff is on you, whichever opener; the
        // Gunbreaker file's windows (a Fight or Flight back within 9 s of one waits for the buffs) and Phase 1-end hold to
        // Phase 2's Forsaken + 13 s.
        var gst = ((IEnumerable)Prop<object>(Prop<object>(Load(File.ReadAllText(Path.Combine(examples, "GNB_ST.json")), Path.Combine(examples, "GNB_ST.json")), "Set"), "Defines")).Cast<object>()
            .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
        E2E("PLD_ST: Dancing Mad opener Fight or Flight once a raid buff is up, even with the standard opener (optDmuAlign); outside it as before",
            pd["optDmuAlign"] == "1" && pd["dmuAlign"] == "optDmuAlign && zone == 1363 && inCombat"
            && FofOk(1, 1, 2, 0, dmu: 1, buffs: 1) && !FofOk(1, 1, 2, 0, dmu: 1, buffs: 0) && !FofOk(1, 1, 2, 0, dmu: 0, buffs: 1) && FofOk(0, 1, 2, 0, dmu: 1, buffs: 0));
        double P2(double ct, double cd, int mm, int ue, int fz, double fzT) => Eval("p2Wait", new()
        {
            ["p2Wait"] = pd["p2Wait"].Replace("cd(FightOrFlight)", "fcd").Replace("castsSeen(MysteryMagic)", "mm").Replace("castsSeen(UltimateEmbrace)", "ue").Replace("combatTime", "ct"),
            ["p2Window"] = pd["p2Window"].Replace("castsSeen(Forsaken)", "fz").Replace("sinceCast(Forsaken)", "fzT"),
            ["dmuAlign"] = "1", ["fcd"] = $"{cd}", ["mm"] = $"{mm}", ["ue"] = $"{ue}", ["ct"] = $"{ct}", ["fz"] = $"{fz}", ["fzT"] = $"{fzT}"
        });
        E2E("PLD_ST: Dancing Mad Fight or Flight held from Phase 1's third Mystery Magic (or if back after 198 s) to Phase 2's Forsaken + 13 s; the Gunbreaker windows",
            pd["dmuWin"] == gst["dmuWin"] && pd["alignWait"] == gst["alignWait"] && pd["p2Window"] == gst["p2Window"]
            && pd["fofHold"] == "p2Wait || alignWait" && R(stRules, "Fight or Flight").GetType().GetProperty("WhenSource")!.GetValue(R(stRules, "Fight or Flight"))!.ToString()!.Contains("!fofHold")
            && P2(150, 0, 2, 0, 0, 0) == 0 && P2(150, 55, 2, 0, 0, 0) == 1 && P2(188, 0, 3, 0, 0, 0) == 1 && P2(215, 0, 3, 1, 0, 0) == 1
            && P2(240, 0, 3, 1, 1, 12.9) == 1 && P2(242, 0, 3, 1, 1, 13.0) == 0 && P2(300, 0, 3, 2, 2, 60) == 0
            && pd["fofCd"].Contains("if(p2Wait, max(cd(FightOrFlight), fofRelease)") && pd["fofRelease"] == gst["nmRelease"],
            $"{P2(150, 0, 2, 0, 0, 0)} {P2(188, 0, 3, 0, 0, 0)} {P2(242, 0, 3, 1, 1, 13.0)}");
    }
    var planPath = Path.Combine(examples, "DMU_Mit_PLD.json");
    var planText = File.ReadAllText(planPath);
    var plan = Load(planText, planPath);
    var planSet = Prop<object>(plan, "Set");
    var planRules = RuleList(planSet);
    E2E("DMU_Mit_PLD: layer, zone 1363, replaces Fast Blade + Total Eclipse", Prop<bool>(planSet, "Layer") && Prop<string>(planSet, "WhenSource").Contains("1363")
        && ((HashSet<uint>)Prop<object>(planSet, "Replaces")).SetEquals([9u, 7381u]));
    E2E("DMU_Mit_PLD: Guardian through Sentinel's hook, Intervention on the other tank", Prop<bool>(R(planRules, "Guardian (buster)"), "Hook") && Prop<uint>(R(planRules, "Guardian (buster)"), "ActionId") == 17
        && R(planRules, "Intervention (other tank's buster)").GetType().GetProperty("TargetSource")!.GetValue(R(planRules, "Intervention (other tank's buster)"))?.ToString() == "tank");
    var manual = new uint[] { 30, 7385, 27, 7533, 7537 }; // Hallowed Ground, Passage of Arms, Cover, Provoke, Shirk
    // Hallowed Ground (2026-11-15): only the plan's one rule, behind optHallowedGround (default 0), as Superbolide is.
    // Passage of Arms (2026-11-26, user: "Time passage of arms before Light of Judgement 2 as OT"): only the plan's two
    // Light of Judgment #2 rules, behind optLoj2Passage.
    E2E("PLD files never press Cover, Provoke or Shirk; Hallowed Ground only in DMU_Mit_PLD behind optHallowedGround, Passage of Arms only there for the Light of Judgment windows (loj1Passage, loj2Passage, loj3Passage)",
        new[] { "PLD_ST.json", "PLD_AoE.json", "DMU_Mit_PLD.json" }.All(f => RuleList(Rules(f)).All(r => !manual.Contains(Prop<uint>(r, "ActionId"))
            || f == "DMU_Mit_PLD.json" && Prop<uint>(r, "ActionId") == 30 && Prop<string>(r, "WhenSource") == "hgWhen && noHg"
            || f == "DMU_Mit_PLD.json" && Prop<uint>(r, "ActionId") == 7385 && (Prop<string>(r, "WhenSource").StartsWith("loj1Passage") || Prop<string>(r, "WhenSource").StartsWith("loj2Passage") || Prop<string>(r, "WhenSource").StartsWith("loj3Passage"))))
        && File.ReadAllText(Path.Combine(examples, "DMU_Mit_PLD.json")).Contains("\"hgWhen\": \"optHallowedGround && ("));
    // Bulwark (22) on the tankbusters (the user's request, 2026-10-22): the DMU plan's busters and the marker elsewhere.
    E2E("DMU_Mit_PLD presses Bulwark on the busters", Prop<uint>(R(planRules, "Bulwark (buster)"), "ActionId") == 22);
    // Interject and Low Blow on enemy casts (2026-11-05, user: "add it to all tank single target custom rules"; the AoE files
    // 2026-11-23, user: "apply the retarget lowblow/interject ... to all tank AoE and ST custom rules"): every tank single-target
    // and AoE file, outside Dancing Mad, behind its option (on), aimed by the interrupt / stun target kinds; Low Blow only when
    // Interject isn't taking the cast; ahead of the oGCDs (the tankbuster rules too).
    foreach (var f in new[] { "GNB_ST.json", "PLD_ST.json", "WAR_ST.json", "GNB_AoE.json", "PLD_AoE.json", "WAR_AoE.json" })
    {
        var rs = RuleList(Rules(f));
        var ij = R(rs, "Interject (an enemy's cast)"); var lb = R(rs, "Low Blow (a trash enemy's cast)");
        string Tgt(object r) => r.GetType().GetProperty("TargetSource")!.GetValue(r)?.ToString() ?? "";
        var fd = ((IEnumerable)Prop<object>(Rules(f), "Defines")).Cast<object>()
            .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
        E2E($"{f}: Interject (interrupt target) and Low Blow (stun target) on enemy casts, outside Dancing Mad, woven, options on",
            Prop<uint>(ij, "ActionId") == 7538 && Prop<uint>(lb, "ActionId") == 7540 && Tgt(ij) == "interrupt" && Tgt(lb) == "stun"
            && Prop<bool>(ij, "Weave") && Prop<bool>(lb, "Weave")
            && Prop<string>(ij, "WhenSource") == "optInterject && inCombat && zone != 1363 && interruptible"
            && Prop<string>(lb, "WhenSource") == "optLowBlow && inCombat && zone != 1363 && stunnable && !(optInterject && interruptible && ready(Interject))"
            && fd["optInterject"] == "1" && fd["optLowBlow"] == "1" && rs.IndexOf(ij) < rs.IndexOf(lb), $"{Tgt(ij)} {Tgt(lb)}");
    }
    E2E("PLD_ST / PLD_AoE press Bulwark on the tankbuster marker",
        new[] { "PLD_ST.json", "PLD_AoE.json" }.All(f => RuleList(Rules(f)).Any(r => Prop<uint>(r, "ActionId") == 22 && Prop<string>(r, "Name") == "Bulwark (tankbuster marker)")));
    object Opt(object loaded, string name) => ((IEnumerable)Prop<object>(loaded, "Options")).Cast<object>().First(o => Prop<string>(o, "Name") == name);
    var slot = Opt(plan, "optTankSlot");
    E2E("DMU_Mit_PLD option optTankSlot = 0 (Auto: the BossMod party role, MT if none), labelled, 3 choices", Prop<string>(slot, "Value") == "0" && Prop<string>(slot, "Label") == "Tank slot"
        && ((IEnumerable)Prop<object>(slot, "Choices")).Cast<object>().Count() == 3);
    var withOptions = engine.GetMethod("CompileWithOptions", BindingFlags.NonPublic | BindingFlags.Static)!;
    var ot = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optTankSlot"] = "2" }])!;
    E2E("DMU_Mit_PLD compiles with optTankSlot = 2 (OT)", Errors(ot).Count == 0 && Prop<string>(Opt(ot, "optTankSlot"), "Value") == "2", string.Join(" | ", Errors(ot)));
    // 2026-11-26 (user: "update DMU_Mit_PLD.json with the same features as the GNB options when OT is selected"): Iron Will
    // as OT with the Gunbreaker plan's Royal Guard windows (released at once until 8.5 s, back on woven before Revolting Ruin
    // III #1 or in its bar's first 4 s), and Ultimate Embrace #1 alone for a Warrior MT (optUe1Holmgang): Rampart/Guardian,
    // Holy Sheltron and Bulwark leave it; Intervention on the MT keeps ueCast.
    {
        Dictionary<string, string> Defs(string file) => ((IEnumerable)Prop<object>(Rules(file), "Defines")).Cast<object>()
            .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
        var pd = Defs("DMU_Mit_PLD.json");
        var gd = Defs("DMU_Mit_GNB.json");
        var iwOff = R(planRules, "Release Iron Will (OT, until Revolting Ruin III #1)");
        var iwOn = R(planRules, "Iron Will (OT, before Revolting Ruin III #1)");
        E2E("DMU_Mit_PLD: Iron Will as OT (optOtStance, on): the Gunbreaker plan's Royal Guard windows; released at once through Iron Will's hook, back on woven; after Hallowed Ground",
            pd["optOtStance"] == "1" && pd["stanceOff"] == gd["stanceOff"] && pd["stanceOn"] == gd["stanceOn"]
            && Prop<uint>(iwOff, "ActionId") == 28 && Prop<bool>(iwOff, "Hook") && !Prop<bool>(iwOff, "Weave") && Prop<string>(iwOff, "WhenSource") == "stanceOff && buff(IronWill)"
            && Prop<uint>(iwOn, "ActionId") == 28 && Prop<bool>(iwOn, "Weave") && Prop<string>(iwOn, "WhenSource") == "stanceOn && !buff(IronWill)"
            && planRules.IndexOf(iwOff) == 1 && planRules.IndexOf(iwOn) == 2
            && planRules.Where(r => r != iwOff && Prop<string>(r, "Name") is not ("Sprint (Wings of Destruction bait, last chance)" or "Passage of Arms (Light of Judgment #2, OT, last chance)" or "Passage of Arms (Phase 2 Light of Judgment, last chance)" or "Divine Veil (Light of Judgment #2, MT, last chance)" or "Passage of Arms (Light of Judgment #1, MT, last chance)")).All(r => Prop<bool>(r, "Weave")));
        // 2026-11-26 (user: "add the sprint timing for the end of p2"): the Gunbreaker plan's Wings of Destruction Sprint.
        var spW = R(planRules, "Sprint (Wings of Destruction bait)");
        var spL = R(planRules, "Sprint (Wings of Destruction bait, last chance)");
        E2E("DMU_Mit_PLD: Sprint for the Wings of Destruction bait (optWingsSprint, on): the Gunbreaker plan's window, woven, at once as the second Wings starts, before the Wings stack",
            pd["optWingsSprint"] == "1" && pd["wingsSprint"] == gd["wingsSprint"] && Prop<uint>(spW, "ActionId") == 3 && Prop<bool>(spW, "Weave") && Prop<string>(spW, "WhenSource") == "wingsSprint"
            && Prop<uint>(spL, "ActionId") == 3 && !Prop<bool>(spL, "Weave") && Prop<string>(spL, "WhenSource") == "wingsSprint && castsSeen(WingsOfDestruction) == 2"
            && planRules.IndexOf(spW) < planRules.IndexOf(R(planRules, "Guardian (buster, with Rampart)")));
        // 2026-11-26 (user: "Fix the Reprisal and Knight's Benediction timing"; scripts/dmu_press_timeline.py on that day's
        // pulls). Knight's Resolve is 4 s: Holy Sheltron's lands as you press it, Intervention's 0.8 s later on the other tank.
        // Revolting Ruin III hits +5.1 and +8.2-8.4, Hyperdrive +8.1, +10.2, +12.3, Thunder III +5.1 or +8.1.
        double Start(string define, string anchor)
        {
            var m = System.Text.RegularExpressions.Regex.Match(pd[define], System.Text.RegularExpressions.Regex.Escape($"sinceCast({anchor}) >= ") + @"([\d.]+)");
            return m.Success ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1;
        }
        var rrSh = Start("sheltronWhen", "RevoltingRuinIII"); var hdSh = Start("sheltronWhen", "LightOfJudgment");
        // Thunder III since 2026-12-03: by whose hit is first, "if(thFirst, 1.4, 4.4)" (checked with the Thunder III block).
        var rrIv = Start("coTankWhen", "RevoltingRuinIII"); var hdIv = Start("coTankWhen", "LightOfJudgment");
        E2E("DMU_Mit_PLD: Knight's Resolve reaches the big Revolting Ruin III hit (+8.4) and two Hyperdrive hits from each window's start",
            rrSh + 4 >= 8.4 && rrSh <= 5.0 && hdSh + 4 >= 10.2 && hdSh <= 8.0
            && rrIv + 0.8 + 4 >= 8.4 && rrIv + 0.8 <= 5.0 && hdIv + 0.8 + 4 >= 10.2 && hdIv + 0.8 <= 8.0,
            $"Sheltron RR3 {rrSh} HD {hdSh}; Intervention RR3 {rrIv} HD {hdIv}");
        E2E("DMU_Mit_PLD: Bulwark's 10 s reach Hyperdrive #1's last hit (+12.3); no spare-Oath Holy Sheltron / Intervention before Revolting Ruin III #1 has hit",
            pd["bulwarkWhen"].Contains("hd1Mine && sinceCast(LightOfJudgment) >= 2.5") && pd["oathFree"].StartsWith("optFreeOath && !oathOpener && ")
            && pd["oathOpener"] == "castsSeen(RevoltingRuinIII) == 0 || castsSeen(RevoltingRuinIII) == 1 && sinceCast(RevoltingRuinIII) < 9");
        // The third Mystery Magic's Reprisal from Graven Image #3 + 12 s (the user leaves Kefka before the cast), as in the
        // Gunbreaker plan; it still reaches Flagrant Fire III (Graven Image +26.6) after landing 0.6 s after the press.
        E2E("DMU_Mit_PLD: the OT's third Mystery Magic Reprisal from Graven Image #3 + 12 s, the Gunbreaker plan's window",
            pd["otMm3Rep"] == gd["otMm3Rep"] && pd["otMm3Rep"].Contains("sinceCast(GravenImage) >= 12.0") && 12.0 + 0.6 + 15 >= 26.6);
        // Passage of Arms for Light of Judgment #2 as OT: Arms Up (5 s) lands 0.6-0.7 s after the press and stays after the
        // channel ends, so a press up to 4.4 s into the cast covers its hit (+5.0); the window ends at 4.0 and starts at 1.5.
        var poaW = R(planRules, "Passage of Arms (Light of Judgment #2, OT)");
        var poaL = R(planRules, "Passage of Arms (Light of Judgment #2, OT, last chance)");
        double PoaWin(double t, int ot, int loj, int opt = 1) => Eval("loj2Passage", new()
        {
            ["loj2Passage"] = pd["loj2Passage"].Replace("castsSeen(LightOfJudgment)", "lojN").Replace("enemyCast(LightOfJudgment)", "lojCasting").Replace("sinceCast(LightOfJudgment)", "lojT"),
            ["optLoj2Passage"] = $"{opt}", ["ot"] = $"{ot}", ["lojN"] = $"{loj}", ["lojCasting"] = t < 4.7 ? "1" : "0", ["lojT"] = $"{t}"
        });
        E2E("DMU_Mit_PLD: Passage of Arms (7385) for Light of Judgment #2 as OT (optLoj2Passage, on): woven 1.5-4.0 s into the cast, at once from 3.4 s; not as MT or at #1/#3",
            pd["optLoj2Passage"] == "1" && Prop<uint>(poaW, "ActionId") == 7385 && Prop<bool>(poaW, "Weave") && Prop<string>(poaW, "WhenSource") == "loj2Passage"
            && Prop<uint>(poaL, "ActionId") == 7385 && !Prop<bool>(poaL, "Weave") && Prop<string>(poaL, "WhenSource") == "loj2Passage && sinceCast(LightOfJudgment) >= 3.4"
            && PoaWin(1.4, 1, 2) == 0 && PoaWin(1.5, 1, 2) == 1 && PoaWin(3.9, 1, 2) == 1 && PoaWin(4.0, 1, 2) == 0 && 3.9 + 0.7 <= 5.0
            && PoaWin(2.5, 0, 2) == 0 && PoaWin(2.5, 1, 1) == 0 && PoaWin(2.5, 1, 3) == 0 && PoaWin(2.5, 1, 2, opt: 0) == 0);
        // 2026-11-29 (user: "Passage of arms on Light of Judgement 1 for MT PLD"): the second one's window on the first, as MT
        // (516 MT presses by 32 Paladins since Oct 1: by +4.4 Arms Up on a median 62% of the players hit, later on none).
        double Poa1(double t, int ot, int loj, int opt = 1) => Eval("loj1Passage", new()
        {
            ["loj1Passage"] = pd["loj1Passage"].Replace("castsSeen(LightOfJudgment)", "lojN").Replace("enemyCast(LightOfJudgment)", "lojCasting").Replace("sinceCast(LightOfJudgment)", "lojT"),
            ["optLoj1Passage"] = $"{opt}", ["ot"] = $"{ot}", ["lojN"] = $"{loj}", ["lojCasting"] = t < 4.7 ? "1" : "0", ["lojT"] = $"{t}"
        });
        var poa1W = R(planRules, "Passage of Arms (Light of Judgment #1, MT)");
        var poa1L = R(planRules, "Passage of Arms (Light of Judgment #1, MT, last chance)");
        E2E("DMU_Mit_PLD: Passage of Arms for Light of Judgment #1 as MT (optLoj1Passage, on): woven 1.5-4.0 s into the cast, at once from 3.4 s; not as OT or at #2; before the MT's Reprisal",
            pd["optLoj1Passage"] == "1" && pd["loj1Passage"] == pd["loj2Passage"].Replace("optLoj2Passage && ot && ", "optLoj1Passage && !ot && ").Replace("castsSeen(LightOfJudgment) == 2", "castsSeen(LightOfJudgment) == 1")
            && Prop<uint>(poa1W, "ActionId") == 7385 && Prop<bool>(poa1W, "Weave") && Prop<string>(poa1W, "WhenSource") == "loj1Passage"
            && Prop<uint>(poa1L, "ActionId") == 7385 && !Prop<bool>(poa1L, "Weave") && Prop<string>(poa1L, "WhenSource") == "loj1Passage && sinceCast(LightOfJudgment) >= 3.4"
            && Poa1(1.4, 0, 1) == 0 && Poa1(1.5, 0, 1) == 1 && Poa1(3.9, 0, 1) == 1 && Poa1(4.0, 0, 1) == 0 && Poa1(2.5, 1, 1) == 0 && Poa1(2.5, 0, 2) == 0 && Poa1(2.5, 0, 1, opt: 0) == 0
            && planRules.IndexOf(poa1L) < planRules.IndexOf(R(planRules, "Reprisal (plan)")));
        // 2026-11-27 (user: "weave in another Passage of Arms before the last Judgement of Light at the start of Trines in P2
        // right before the P3 cutscene"): Phase 2's Light of Judgment (the third; Trine 13 s later), the same window, either slot.
        var poa3W = R(planRules, "Passage of Arms (Phase 2 Light of Judgment)");
        var poa3L = R(planRules, "Passage of Arms (Phase 2 Light of Judgment, last chance)");
        E2E("DMU_Mit_PLD: Passage of Arms for Phase 2's Light of Judgment (optLoj3Passage, on): the second one's window on the third, in either slot, woven then at once from 3.4 s",
            pd["optLoj3Passage"] == "1" && pd["loj3Passage"] == pd["loj2Passage"].Replace("optLoj2Passage && ot && ", "optLoj3Passage && ").Replace("castsSeen(LightOfJudgment) == 2", "castsSeen(LightOfJudgment) == 3")
            && Prop<uint>(poa3W, "ActionId") == 7385 && Prop<bool>(poa3W, "Weave") && Prop<string>(poa3W, "WhenSource") == "loj3Passage"
            && Prop<uint>(poa3L, "ActionId") == 7385 && !Prop<bool>(poa3L, "Weave") && Prop<string>(poa3L, "WhenSource") == "loj3Passage && sinceCast(LightOfJudgment) >= 3.4");
        var own = pd["bigWin"] + pd["sheltronWhen"] + pd["bulwarkWhen"];
        E2E("DMU_Mit_PLD: Ultimate Embrace #1 alone for a Warrior MT (optUe1Holmgang, off): the Gunbreaker plan's defines; Rampart/Guardian, Holy Sheltron, Bulwark use them; Intervention unchanged",
            pd["optUe1Holmgang"] == "0" && pd["ue1Solo"] == gd["ue1Solo"] && pd["ue1Stack"] == gd["ue1Stack"] && pd["ueCastMine"] == gd["ueCastMine"]
            && pd["bigWin"].Contains("|| ue1Stack ||") && pd["sheltronWhen"].Contains("|| ueCastMine ||") && pd["bulwarkWhen"].Contains("|| ueCastMine ||")
            && !System.Text.RegularExpressions.Regex.IsMatch(own, @"\bue1Win\b|\bueCast\b") && pd["coTankWhen"].EndsWith("|| ueCoTank)"));
        // 2026-11-28 (user: "Intervention is going off at the wrong time between P1 and P2"): the spare Oath is kept from
        // Mystery Magic #3 to Ultimate Embrace #1 (it went on an Intervention on the MT there in 22 of the user's 23 OT pulls
        // of Nov 26-28, leaving 50-95 at the cast), and Ultimate Embrace's Intervention goes with 100 Oath or after the Holy
        // Sheltron for it (which sorts first): its 0.8 s landing and 4 s Resolve reach the hit 0.3 s after the 4.7 s bar.
        double UeCo(string castIn, int oath, int sheltron) => Eval("ueCoTank", new()
        {
            ["ueCoTank"] = pd["ueCoTank"].Replace("enemyCastIn(UltimateEmbrace)", "ueIn").Replace("enemyCast(UltimateEmbrace)", "1").Replace("buff(HolySheltron)", "hs"),
            ["ueIn"] = castIn, ["oath"] = $"{oath}", ["hs"] = $"{sheltron}"
        });
        double OathFreeAt(int mm, int ue, int oath) => Eval("oathFree", new()
        {
            ["oathFree"] = pd["oathFree"], ["oathHold"] = "0", ["oathTransition"] = pd["oathTransition"].Replace("castsSeen(MysteryMagic)", "mmN").Replace("castsSeen(UltimateEmbrace)", "ueN"),
            ["optFreeOath"] = "1", ["oathOpener"] = "0", ["oathSoon"] = "0", ["mmN"] = $"{mm}", ["ueN"] = $"{ue}", ["oath"] = $"{oath}"
        });
        var shB = planRules.IndexOf(R(planRules, "Holy Sheltron (buster)")); var ivB = planRules.IndexOf(R(planRules, "Intervention (other tank's buster)"));
        E2E("DMU_Mit_PLD: spare Oath kept from Mystery Magic #3 to Ultimate Embrace #1; its Intervention 0.5-4.1 s into the bar with 100 Oath or after Holy Sheltron",
            pd["oathTransition"] == "castsSeen(MysteryMagic) == 3 && castsSeen(UltimateEmbrace) == 0" && pd["oathFree"].Contains("&& !oathTransition &&")
            && OathFreeAt(3, 0, 100) == 0 && OathFreeAt(2, 0, 100) == 1 && OathFreeAt(3, 1, 100) == 1
            && UeCo("4.3", 100, 0) == 0 && UeCo("4.1", 100, 0) == 1 && UeCo("0.7", 100, 0) == 1 && UeCo("0.6", 100, 0) == 0
            && UeCo("2.0", 50, 0) == 0 && UeCo("2.0", 50, 1) == 1 && shB < ivB
            && 4.7 - 4.2 + 0.8 + 4 >= 5.0 && 4.7 - 0.6 + 0.8 <= 5.0, pd["ueCoTank"]);
        // 2026-11-28 (user: "Make sure the MT positions have mitigations properly configured"; the user's first Paladin MT
        // pulls) and 2026-11-29 ("fix the double sheltron for the first hyperdrive"): no spare-Oath Holy Sheltron or
        // Intervention, even at 100 Oath, from the second Mystery Magic to Hyperdrive #1's end and from the first Wings to
        // Ultimate Embrace #2's bar (oathHold), in either slot; Light of Judgment #2's MT Reprisal from 1.0 s (the
        // invulnerability takes the weave from 4.0 s) and its Veil to 4.8 s, at once from 3.6 s.
        double Hold(int mm, int loj, double sLoj, int wings, int ue, int ueCasting) => Eval("oathHold", new()
        {
            ["oathHold"] = pd["oathHold"].Replace("castsSeen(MysteryMagic)", "cMM").Replace("castsSeen(LightOfJudgment)", "cL").Replace("sinceCast(LightOfJudgment)", "sL")
                .Replace("castsSeen(WingsOfDestruction)", "cW").Replace("castsSeen(UltimateEmbrace)", "cU").Replace("enemyCast(UltimateEmbrace)", "uC"),
            ["cMM"] = $"{mm}", ["cL"] = $"{loj}", ["sL"] = $"{sLoj}", ["cW"] = $"{wings}", ["cU"] = $"{ue}", ["uC"] = $"{ueCasting}"
        });
        double SpareAt100(int hold) => Eval("oathFree", new()
        {
            ["oathFree"] = pd["oathFree"], ["oathHold"] = $"{hold}", ["optFreeOath"] = "1", ["oathOpener"] = "0", ["oathTransition"] = "0", ["oathSoon"] = "1", ["oath"] = "100"
        });
        E2E("DMU_Mit_PLD: no spare-Oath Holy Sheltron or Intervention, even at 100 Oath, from Mystery Magic #2 to Hyperdrive #1's end or from Wings #1 to Ultimate Embrace #2",
            pd["oathFree"].Contains("&& !oathHold &&") && !pd.ContainsKey("coTankSoon")
            && SpareAt100(1) == 0 && SpareAt100(0) == 1
            && Hold(2, 0, 999, 0, 0, 0) == 1 && Hold(2, 1, 3.5, 0, 0, 0) == 1 && Hold(2, 1, 10.9, 0, 0, 0) == 1 && Hold(2, 1, 11, 0, 0, 0) == 0
            && Hold(1, 0, 999, 0, 0, 0) == 0 && Hold(3, 2, 5, 0, 0, 0) == 0 && Hold(3, 3, 30, 1, 1, 0) == 1 && Hold(3, 3, 40, 2, 2, 1) == 1 && Hold(3, 3, 50, 2, 2, 0) == 0,
            pd["oathHold"]);
        var veilLast = R(planRules, "Divine Veil (Light of Judgment #2, MT, last chance)");
        E2E("DMU_Mit_PLD: Light of Judgment #2 as MT: Reprisal from 1.0 s, the Veil to 4.8 s and at once from 3.6 s",
            pd["mtLoj2Rep"] == "castsSeen(LightOfJudgment) == 2 && enemyCastIn(LightOfJudgment) < 4.0 && enemyCastIn(LightOfJudgment) > 0.4"
            && pd["mtLoj2Veil"].EndsWith("enemyCastIn(LightOfJudgment) > 0.2")
            && pd["mtLoj2Last"] == "castsSeen(LightOfJudgment) == 2 && enemyCast(LightOfJudgment) && enemyCastIn(LightOfJudgment) < 1.4 && enemyCastIn(LightOfJudgment) > 0.2"
            && Prop<uint>(veilLast, "ActionId") == 3540 && !Prop<bool>(veilLast, "Weave") && Prop<string>(veilLast, "WhenSource") == "optSheetMit && !ot && mtLoj2Last && partyWith(1604) == 0"
            && planRules.IndexOf(veilLast) == planRules.IndexOf(R(planRules, "Divine Veil (plan)")) + 1);
        var popts = ((IEnumerable)Prop<object>(plan, "Options")).Cast<object>().ToList();
        E2E("DMU_Mit_PLD.json: every option labelled with help (14 since 2026-11-29: optOtStance, optMtStance, optUe1Holmgang, optWingsSprint, optLoj1Passage, optLoj2Passage, optLoj3Passage)", popts.Count == 14 && popts.All(o => !string.IsNullOrEmpty(Prop<string>(o, "Help")) && Prop<string>(o, "Label") != Prop<string>(o, "Name")),
            string.Join(", ", popts.Select(o => Prop<string>(o, "Name"))));
        foreach (var o in new[] { "optOtStance", "optUe1Holmgang", "optWingsSprint", "optLoj1Passage", "optLoj2Passage", "optLoj3Passage" })
        {
            var on = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optTankSlot"] = "2", [o] = o == "optUe1Holmgang" ? "1" : "0" }])!;
            E2E($"DMU_Mit_PLD compiles as OT with {o} flipped", Errors(on).Count == 0, string.Join(" | ", Errors(on)));
        }
    }
}

// ---- Dancer: two modes (2026-10-23) ----
foreach (var (m, id, aoe, buttons) in new[] { ("DNC_ST_CustomRules", 4200, false, new uint[] { 15989 }), ("DNC_AoE_CustomRules", 4230, true, new uint[] { 15993 }) })
{
    E2E($"{m} = {id}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == id && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction({aoe}, false)", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([aoe, false]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's button", rep.SequenceEqual(buttons), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
}
E2E("DNC Custom Rules modes have no conflicts", Attr("DNC_ST_CustomRules", "ConflictingCombosAttribute") is null && Attr("DNC_AoE_CustomRules", "ConflictingCombosAttribute") is null
                                && !Conflicts("DNC_ST_SimpleMode").Contains("DNC_ST_CustomRules") && !Conflicts("DNC_ST_AdvancedMode").Contains("DNC_ST_CustomRules") && !Conflicts("DNC_AoE_AdvancedMode").Contains("DNC_AoE_CustomRules"));
E2E("UI order: DNC Custom Rules between Simple and Advanced", Order("DNC_AoE_SimpleMode") < Order("DNC_ST_CustomRules") && Order("DNC_AoE_CustomRules") < Order("DNC_ST_AdvancedMode"));
// Every other preset on Cascade / Windmill (Simple, Advanced, MultiButton, Procc_Windmill...) has a lower id (the highest id runs first).
E2E("DNC Custom Rules ids are the highest on Cascade / Windmill",
    Enum.GetNames(presetType).Where(p => p.StartsWith("DNC_") && !p.EndsWith("_CustomRules") && Attr(p, "ReplaceSkillAttribute") is { } a
        && ((IEnumerable<CustomAttributeTypedArgument>)a.ConstructorArguments[0].Value!).Any(x => (uint)x.Value! is 15989 or 15993))
        .All(p => (int)Enum.Parse(presetType, p) < 4200));
var dncGauge = Prop<IReadOnlyList<string>>(symbolsType.GetMethod("For")!.Invoke(null, ["DNC"])!, "GaugeFields");
E2E("DNC gauge fields", new[] { "Feathers", "Esprit", "CompletedSteps", "NextStep", "IsDancing" }.All(dncGauge.Contains), string.Join(", ", dncGauge));
E2E("DNC examples embedded", new[] { "DNC_ST", "DNC_AoE", "DMU_Mit_DNC" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));
E2E("partner target kind", RuleTargets.TryParseKind("partner", out var partnerKind) && partnerKind == RuleTarget.Partner && RuleTargets.TryParseKind("dancepartner", out _));
E2E("mouseover target kind", RuleTargets.TryParseKind("mouseover", out var mouseKind) && mouseKind == RuleTarget.MouseOver && RuleTargets.TryParseKind("UIMouseOver", out _));
{
    var castOk = RuleTargets.TryParse("castTarget(Revolting Ruin III) !shield, tank", symbols, out var castSpecs, out var castErr);
    E2E("castTarget(Name) target kind: cast name normalized, filters kept, fallback", castOk && castSpecs.Length == 2 && castSpecs[0].Kind == RuleTarget.CastTarget
        && castSpecs[0].Cast == "revoltingruiniii" && castSpecs[0].Filters.Count == 1 && castSpecs[1].Kind == RuleTarget.Tank, castErr ?? "");
    E2E("castTarget() without a name is an error", !RuleTargets.TryParse("castTarget()", symbols, out _, out var emptyErr) && emptyErr!.Contains("cast name"), emptyErr ?? "");
    // As a filter (2026-11-15): the other tank is "tank !castTarget(RevoltingRuinIII)".
    var filterOk = RuleTargets.TryParse("tank !castTarget(RevoltingRuinIII) !2612, tank castTarget(RevoltingRuinIII)", symbols, out var filterSpecs, out var filterErr);
    E2E("castTarget(Name) target filter: negatable, name normalized, next to status filters", filterOk && filterSpecs.Length == 2
        && filterSpecs[0].Filters is [{ Negate: true, Cast: "revoltingruiniii" }, { Negate: true, Cast: null, StatusId: 2612 }]
        && filterSpecs[1].Filters is [{ Negate: false, Cast: "revoltingruiniii" }], filterErr ?? "");
    E2E("castTarget filter without a name is an error", !RuleTargets.TryParse("tank !castTarget()", symbols, out _, out var filterEmptyErr)
        && filterEmptyErr!.Contains("castTarget filter"), filterEmptyErr ?? "");
}
{
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    object Rules(string file) => Prop<object>(Load(File.ReadAllText(Path.Combine(examples, file)), Path.Combine(examples, file)), "Set");
    List<object> RuleList(object set) => ((IEnumerable)Prop<object>(set, "Rules")).Cast<object>().ToList();
    object R(List<object> rs, string name) => rs.First(r => Prop<string>(r, "Name") == name);
    string? Target(object r) => r.GetType().GetProperty("TargetSource")!.GetValue(r)?.ToString();
    // Sage: a party-list hover takes every Eukrasian Diagnosis first (not the plan's Accretion Diagnoses).
    {
        var dps = RuleList(Rules("SGE_ST_DPS.json"));
        var heal = RuleList(Rules("SGE_ST_Heal.json"));
        var eDiag = new[] { R(dps, "Pre-pull Eukrasian Diagnosis on a tank"), R(dps, "Eukrasian Diagnosis on the boss's target (Addersting below the tank shield count)"),
            R(dps, "Eukrasian Diagnosis (spare Eukrasia)"), R(heal, "Eukrasian Diagnosis (Eukrasia is up)") };
        E2E("SGE: Eukrasian Diagnosis tries the mouseover first", eDiag.All(r => Target(r)!.StartsWith("mouseover, ")),
            string.Join(" | ", eDiag.Select(Target)));
    }
    // White Mage: Revolting Ruin III's Aquaveil and Benisons go to the tank it is cast on; the DPS file's own Benison and
    // Aquaveil stand down in Dancing Mad; Solace before Tetragrammaton on the heal button.
    {
        var whmPlan = RuleList(Rules("DMU_Mit_WHM.json"));
        var dps = RuleList(Rules("WHM_ST_DPS.json"));
        var heal = RuleList(Rules("WHM_ST_Heal.json"));
        E2E("WHM plan: Revolting Ruin III's Aquaveil and Benison on castTarget(RevoltingRuinIII)",
            Target(R(whmPlan, "Aquaveil on Revolting Ruin III's tank")) == "castTarget(RevoltingRuinIII) !82 !409 !810 !811 !3255 !1836"
            && Target(R(whmPlan, "Divine Benison on Revolting Ruin III's tank (one for each hit)")) == "castTarget(RevoltingRuinIII) !DivineBenison !82 !409 !810 !811 !3255 !1836");
        var names = heal.Select(r => Prop<string>(r, "Name")).ToList();
        E2E("WHM heal button: Afflatus Solace before Tetragrammaton", names.IndexOf("Afflatus Solace") >= 0 && names.IndexOf("Afflatus Solace") < names.IndexOf("Tetragrammaton (after Afflatus Solace)"));
        E2E("WHM DPS: Tetragrammaton after Solace, Solace as the spot heal", dps.Any(r => Prop<string>(r, "Name") == "Tetragrammaton (spot heal, after Afflatus Solace)")
            && dps.Any(r => Prop<string>(r, "Name") == "Afflatus Solace (spot heal)"));
        // Level-100 dungeon tuning (2026-10-27): Holy III right before Glare III; the pack switch and the DoT check
        // stand down in Dancing Mad.
        var dpsNames = dps.Select(r => Prop<string>(r, "Name")).ToList();
        E2E("WHM DPS: Holy III for a pack right before Glare III", dpsNames.IndexOf("Holy III (a pack)") >= 0
            && dpsNames.IndexOf("Holy III (a pack)") + 1 == dpsNames.IndexOf("Glare III"));
        string Text(string file) => File.ReadAllText(Path.Combine(examples, file));
        E2E("dungeon pack switch and DoT check are off in Dancing Mad",
            Text("WHM_ST_DPS.json").Contains("\"aoeNow\": \"!planZone && ") && Text("WHM_ST_DPS.json").Contains("\"dotWorth\": \"planZone || ")
            && Text("SGE_ST_DPS.json").Contains("\"aoeNow\": \"!planZone && ") && Text("SGE_ST_DPS.json").Contains("\"dotWorth\": \"planZone || ")
            && Text("SGE_ST_DPS.json").Contains("\"dyskMove\": \"!planZone && ") && Text("SGE_AoE_DPS.json").Contains("|| zone != 1363 && optDotCheck && ttk < 12.75"));
        E2E("ttk value registered", fnNames.Contains("ttk"));
    }
    foreach (var f in new[] { "DNC_ST.json", "DNC_AoE.json" })
    {
        var rs = RuleList(Rules(f));
        E2E($"{f}: Closed Position on the partner target kind", Target(R(rs, "Closed Position")) == "partner" && Prop<uint>(R(rs, "Closed Position"), "ActionId") == 16006);
        E2E($"{f}: the four steps by id, each gated on the gauge's next step", new[] { ("Emboite", 15999u), ("Entrechat", 16000u), ("Jete", 16001u), ("Pirouette", 16002u) }
            .All(x => Prop<uint>(R(rs, x.Item1), "ActionId") == x.Item2 && Prop<string>(R(rs, x.Item1), "WhenSource").Contains("gauge(NextStep)")));
        E2E($"{f}: finishes through Standard / Technical Step's hook", Prop<bool>(R(rs, "Standard Finish"), "Hook") && Prop<uint>(R(rs, "Standard Finish"), "ActionId") == 15997
            && Prop<bool>(R(rs, "Technical Finish"), "Hook") && Prop<uint>(R(rs, "Technical Finish"), "ActionId") == 15998);
        E2E($"{f}: a held finish waits (Wait) rather than falling through to a GCD the dance blocks", Prop<uint>(R(rs, "Hold the finish (no enemy in range)"), "ActionId") == 1000004);
    }
    var planPath = Path.Combine(examples, "DMU_Mit_DNC.json");
    var planText = File.ReadAllText(planPath);
    var plan = Load(planText, planPath);
    var planSet = Prop<object>(plan, "Set");
    var planRules = RuleList(planSet);
    E2E("DMU_Mit_DNC: layer, zone 1363, replaces Cascade + Windmill", Prop<bool>(planSet, "Layer") && Prop<string>(planSet, "WhenSource").Contains("1363")
        && ((HashSet<uint>)Prop<object>(planSet, "Replaces")).SetEquals([15989u, 15993u]));
    E2E("DMU_Mit_DNC: Improvised Finish first, through Improvisation's hook, not woven", Prop<string>(planRules[0], "Name") == "Improvised Finish"
        && Prop<bool>(planRules[0], "Hook") && Prop<uint>(planRules[0], "ActionId") == 16014 && !Prop<bool>(planRules[0], "Weave"));
    E2E("DMU_Mit_DNC: Shield Samba woven, Improvisation woven", Prop<uint>(R(planRules, "Shield Samba (plan)"), "ActionId") == 16012 && Prop<bool>(R(planRules, "Shield Samba (plan)"), "Weave")
        && Prop<uint>(R(planRules, "Improvisation (plan)"), "ActionId") == 16014 && Prop<bool>(R(planRules, "Improvisation (plan)"), "Weave"));
    var withOptionsDnc = engine.GetMethod("CompileWithOptions", BindingFlags.NonPublic | BindingFlags.Static)!;
    E2E("DNC files never press En Avant",
        new[] { "DNC_ST.json", "DNC_AoE.json", "DMU_Mit_DNC.json" }.All(f => RuleList(Rules(f)).All(r => Prop<uint>(r, "ActionId") != 16010)));
    E2E("DNC files: Curing Waltz only woven, under optWaltzHp party average, never with an Accretion up; not in the plan file",
        new[] { "DNC_ST.json", "DNC_AoE.json" }.All(f => RuleList(Rules(f)).Where(r => Prop<uint>(r, "ActionId") == 16015).ToList() is [var w]
            && Prop<bool>(w, "Weave") && Prop<string>(w, "WhenSource").Contains("partyAvgHp < optWaltzHp") && Prop<string>(w, "WhenSource").Contains("!accretion")
            && File.ReadAllText(Path.Combine(examples, f)) is var t && t.Contains("\"optWaltzHp\": \"40\"") && t.Contains("\"accretion\": \"zone == 1363 && partyWith(1604) > 0\""))
        && RuleList(planSet).All(r => Prop<uint>(r, "ActionId") != 16015));
    foreach (var f in new[] { "DNC_ST.json", "DNC_AoE.json" })
    {
        var p = Path.Combine(examples, f);
        var errs = Errors(Load(File.ReadAllText(p), p));
        E2E($"{f} on disk compiles with no errors", errs.Count == 0, string.Join(" | ", errs));
        var off0 = withOptionsDnc.Invoke(null, [File.ReadAllText(p), p, new Dictionary<string, string> { ["optWaltzHp"] = "0" }])!;
        E2E($"{f} compiles with optWaltzHp = 0", Errors(off0).Count == 0, string.Join(" | ", Errors(off0)));
    }
    var withOptions = engine.GetMethod("CompileWithOptions", BindingFlags.NonPublic | BindingFlags.Static)!;
    var off = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optSamba"] = "0", ["optImprovisation"] = "0" }])!;
    E2E("DMU_Mit_DNC compiles with optSamba = 0, optImprovisation = 0", Errors(off).Count == 0, string.Join(" | ", Errors(off)));
    var stPath = Path.Combine(examples, "DNC_ST.json");
    var guide = withOptions.Invoke(null, [File.ReadAllText(stPath), stPath, new Dictionary<string, string> { ["optEspritHold"] = "80", ["optFeatherWindow"] = "0", ["optRotation"] = "2" }])!;
    E2E("DNC_ST compiles with the guide's pooling (optEspritHold 80, optFeatherWindow 0) and optRotation 2", Errors(guide).Count == 0, string.Join(" | ", Errors(guide)));
    // The standard rotation (2026-11-05, user: "Add the DNC standard rotation as optional"): off by default; on, Saber
    // Dance at 80, three feathers always kept, Tillana at 30 or less when the burst starts at 50 or more, no Finishing Move
    // hold on Flourish. 2026-12-14 (user: "Why ... are Standard Rotation and Dancing Mad opener not ... mutually exclusive?"):
    // the two switches (optDmuOpener, optStandardRotation) are one choice, optRotation: 1 this file's tuning with the Dancing
    // Mad opener, 2 the guide's opener and rotation everywhere. Both on had given the Dancing Mad opener with 80 Esprit pooling.
    {
        var std = withOptions.Invoke(null, [File.ReadAllText(stPath), stPath, new Dictionary<string, string> { ["optRotation"] = "2" }])!;
        var stSet = Prop<object>(Load(File.ReadAllText(stPath), stPath), "Set");
        var dd = ((IEnumerable)Prop<object>(stSet, "Defines")).Cast<object>()
            .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
        var stRules = ((IEnumerable)Prop<object>(stSet, "Rules")).Cast<object>().ToList();
        string Wn(string n) => Prop<string>(stRules.First(r => Prop<string>(r, "Name") == n), "WhenSource");
        double Ev(string expr, int on, int esprit, double techLeft, int zone = 1363) => Eval(expr, new()
        {
            ["stdRotation"] = $"{on}", ["optEspritHold"] = dd["optEspritHold"], ["optFeatherWindow"] = dd["optFeatherWindow"],
            ["optTillanaEsprit"] = dd["optTillanaEsprit"], ["zone"] = $"{zone}",
            ["esprit"] = $"{esprit}", ["techLeft"] = $"{techLeft}",
        });
        E2E("DNC_ST: opener and rotation are one choice (optRotation 1 by default; 2 = the guide's, compiles); the old switches are gone",
            dd["optRotation"] == "1" && dd["stdRotation"] == "optRotation == 2" && !dd.ContainsKey("optStandardRotation") && !dd.ContainsKey("optDmuOpener") && Errors(std).Count == 0,
            string.Join(" | ", Errors(std)));
        E2E("DNC_ST: standard rotation: Saber Dance at 80, feathers always kept, no Flourish hold, and the guide's opener (no Dancing Mad opener with it)",
            Ev(dd["espritHold"], 1, 0, 0) == 80 && Ev(dd["espritHold"], 0, 0, 0) == 50
            // optFeatherWindow 0 by default since 2026-11-29 (user: "feathers are saved to be dumped during the Technical
            // Step 2 minute burst window"): the same as the standard rotation's.
            && Ev(dd["featherWindow"], 1, 0, 0) == 0 && Ev(dd["featherWindow"], 0, 0, 0) == 0 && dd["optFeatherWindow"] == "0" && dd["optFeatherKeep"] == "3"
            && Prop<bool>(stRules.First(r => Prop<string>(r, "Name") == "Fan Dance (feathers)"), "Weave")
            && Ev(dd["dmuOpener"], 1, 0, 0) == 0 && Ev(dd["dmuOpener"], 0, 0, 0) == 1 && Ev(dd["dmuOpener"], 0, 0, 0, 1000) == 0 && dd["dmuOpener"] == "!stdRotation && zone == 1363"
            && dd["flStdBlock"].StartsWith("!stdRotation && ")
            && Wn("Saber Dance (Esprit)") == "(esprit >= espritHold || esprit >= 50 && p2Check) && !retain" && Wn("Fan Dance (feathers)").Contains("techIn < featherWindow || featherWindow == 0"));
        // 2026-12-14 (the phase-change audit on the five top kills): in Dancing Mad's two long absences Flourish goes 4 s
        // before the boss is back, else Standard Step from 6 s before; Phase 2's kill check takes Esprit from 50 and every
        // feather in its last 12 s. Flourish is not held before a leave (tried: its recast then misses the next bursts).
        E2E("DNC_ST / DNC_AoE: Flourish or Standard Step as the boss comes back from a long absence (optLongGaps, on by default)",
            new[] { "DNC_ST.json", "DNC_AoE.json" }.All(f =>
            {
                var set = Rules(f); var rs = RuleList(set);
                var defs = ((IEnumerable)Prop<object>(set, "Defines")).Cast<object>().ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
                var fl = rs.FirstOrDefault(r => Prop<string>(r, "Name") == "Flourish (long gap: the boss is nearly back)");
                var ss = rs.FirstOrDefault(r => Prop<string>(r, "Name") == "Standard Step (long gap: the boss is nearly back)");
                return fl is not null && ss is not null && Prop<uint>(fl, "ActionId") == 16013 && !Prop<bool>(fl, "Weave") && Prop<uint>(ss, "ActionId") == 15997
                    && Prop<string>(fl, "WhenSource").StartsWith("awayLong && backIn < flourishBack && backIn > 0.3 && !dancing && !buff(FinishingMoveReady)")
                    && Prop<string>(ss, "WhenSource") == "awayLong && backIn < stdBack && backIn > 0.3 && !dancing && !buff(FinishingMoveReady) && cd(Flourish) > backIn"
                    && rs.IndexOf(fl) < rs.IndexOf(ss) && rs.IndexOf(ss) < rs.FindIndex(r => Prop<string>(r, "Name") == "Standard Step (P1 -> P2 gap)")
                    && defs["optLongGaps"] == "1" && defs["awayLong"] == "inCombat && !hasTarget && backIn < 90" && defs["flourishBack"] == "4" && defs["stdBack"] == "6"
                    && defs["backIn"].StartsWith("if(!optLongGaps || zone != 1363, 99,") && defs["backIn"].Contains("55.3 - sinceCast(UltimateEmbrace)") && defs["backIn"].Contains("36.1 - sinceCast(UltimaUpsurge)");
            }));
        E2E("DNC_ST: Phase 2's kill check takes the last Esprit and feathers; Flourish isn't held for a leave",
            dd["p2Check"] == "zone == 1363 && castsSeen(LightOfJudgment) == 3 && sinceCast(LightOfJudgment) > 32.8 && sinceCast(LightOfJudgment) < 44.8"
            && Wn("Fan Dance (feathers)").EndsWith("|| techUp || p2Check) && !retain") && !Wn("Flourish").Contains("leave"));
        E2E("DNC_ST: standard rotation Tillana: straight away under 50 Esprit as the burst starts, else at 30 or less",
            Ev(dd["tillanaNow"], 1, 40, 18.5) == 1 && Ev(dd["tillanaNow"], 1, 60, 18.5) == 0 && Ev(dd["tillanaNow"], 1, 40, 12) == 0
            && Ev(dd["tillanaNow"], 1, 30, 12) == 1 && Ev(dd["tillanaNow"], 0, 50, 12) == 1 && Ev(dd["tillanaNow"], 0, 60, 18.5) == 0
            && Wn("Tillana").StartsWith("buff(FlourishingFinish) && (tillanaNow || "));
    }
}

// ---- Warrior: two modes ----
foreach (var (m, id, aoe, buttons) in new[] { ("WAR_ST_CustomRules", 18030, false, new uint[] { 31 }), ("WAR_AoE_CustomRules", 18230, true, new uint[] { 41 }) })
{
    E2E($"{m} = {id}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == id && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction({aoe}, false)", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([aoe, false]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's button", rep.SequenceEqual(buttons), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
}
E2E("WAR Custom Rules modes have no conflicts and run first", Attr("WAR_ST_CustomRules", "ConflictingCombosAttribute") is null && Attr("WAR_AoE_CustomRules", "ConflictingCombosAttribute") is null
                                && !Conflicts("WAR_ST_Simple").Contains("WAR_ST_CustomRules") && !Conflicts("WAR_ST_Advanced").Contains("WAR_ST_CustomRules") && !Conflicts("WAR_AoE_Advanced").Contains("WAR_AoE_CustomRules")
                                && (int)Enum.Parse(presetType, "WAR_ST_CustomRules") > (int)Enum.Parse(presetType, "WAR_ST_Advanced") && (int)Enum.Parse(presetType, "WAR_AoE_CustomRules") > (int)Enum.Parse(presetType, "WAR_AoE_Advanced")
                                && (int)Enum.Parse(presetType, "WAR_ST_CustomRules") > (int)Enum.Parse(presetType, "WAR_ST_Simple") && (int)Enum.Parse(presetType, "WAR_AoE_CustomRules") > (int)Enum.Parse(presetType, "WAR_AoE_Simple"));
E2E("UI order: WAR Custom Rules between Simple and Advanced", Order("WAR_AoE_Simple") < Order("WAR_ST_CustomRules") && Order("WAR_AoE_CustomRules") < Order("WAR_ST_Advanced"));
// Every other preset on Heavy Swing / Overpower has a lower id (the highest id runs first).
E2E("WAR Custom Rules ids are the highest on Heavy Swing / Overpower",
    Enum.GetNames(presetType).Where(p => p.StartsWith("WAR_") && !p.EndsWith("_CustomRules") && Attr(p, "ReplaceSkillAttribute") is { } a
        && ((IEnumerable<CustomAttributeTypedArgument>)a.ConstructorArguments[0].Value!).Any(x => (uint)x.Value! is 31 or 41))
        .All(p => (int)Enum.Parse(presetType, p) < 18030));
var warGauge = Prop<IReadOnlyList<string>>(symbolsType.GetMethod("For")!.Invoke(null, ["WAR"])!, "GaugeFields");
E2E("WAR gauge fields", warGauge.Contains("BeastGauge"), string.Join(", ", warGauge));
E2E("WAR examples embedded", new[] { "WAR_ST", "WAR_AoE", "DMU_Mit_WAR" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));
{
    // Upgraded buttons follow the game through "hook" (an alias id fails after the upgrade, the Tengentsu lesson):
    // Fell Cleave -> Inner Chaos, Decimate -> Chaotic Cyclone, Inner Release -> Primal Wrath, Primal Rend -> Primal
    // Ruination, Raw Intuition -> Bloodwhetting, Vengeance -> Damnation.
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    object Rules(string file) => Prop<object>(Load(File.ReadAllText(Path.Combine(examples, file)), Path.Combine(examples, file)), "Set");
    List<object> RuleList(object set) => ((IEnumerable)Prop<object>(set, "Rules")).Cast<object>().ToList();
    object R(List<object> rs, string name) => rs.First(r => Prop<string>(r, "Name") == name);
    bool Hooked(List<object> rs, string name, uint baseId) => Prop<bool>(R(rs, name), "Hook") && Prop<uint>(R(rs, name), "ActionId") == baseId;
    var st = RuleList(Rules("WAR_ST.json"));
    var aoe = RuleList(Rules("WAR_AoE.json"));
    // As Wrath does: Fell Cleave / Inner Chaos through Inner Beast's hook, Primal Wrath and Primal Ruination by their own ids.
    bool Own(List<object> rs, string name, uint id) => !Prop<bool>(R(rs, name), "Hook") && Prop<uint>(R(rs, name), "ActionId") == id;
    E2E("WAR_ST: Inner Chaos and Fell Cleaves through Inner Beast's hook, Primal Wrath / Ruination by id, Bloodwhetting through Raw Intuition's",
        Hooked(st, "Inner Chaos", 49) && Hooked(st, "Fell Cleave (Inner Release)", 49) && Hooked(st, "Fell Cleave (Inner Release stacks running out)", 49)
        && Hooked(st, "Fell Cleave (raid buffs)", 49) && Own(st, "Primal Wrath", 36924) && Own(st, "Primal Ruination", 36925) && Hooked(st, "Bloodwhetting (tankbuster marker)", 3551));
    E2E("WAR_AoE: Chaotic Cyclone and Decimates through Decimate's hook, Inner Chaos through Inner Beast's, Primal Wrath / Ruination by id",
        Hooked(aoe, "Chaotic Cyclone", 3550) && Hooked(aoe, "Decimate (Inner Release)", 3550) && Hooked(aoe, "Decimate (gauge)", 3550) && Hooked(aoe, "Inner Chaos", 49)
        && Own(aoe, "Primal Wrath", 36924) && Own(aoe, "Primal Ruination", 36925));
    E2E("WAR_ST: level 100 ids (Inner Release, Primal Rend, Upheaval, Storm's Eye, Tomahawk)", Prop<uint>(R(st, "Inner Release"), "ActionId") == 7389 && Prop<uint>(R(st, "Primal Rend"), "ActionId") == 25753
        && Prop<uint>(R(st, "Upheaval"), "ActionId") == 7387 && Prop<uint>(R(st, "Storm's Eye"), "ActionId") == 45 && Prop<uint>(R(st, "Tomahawk (out of melee)"), "ActionId") == 46);
    E2E("WAR_ST / WAR_AoE: last rule is Wait (Wrath's Cease)", new[] { st, aoe }.All(rs => Prop<string>(rs[^1], "Name") == "Nothing to do" && Prop<uint>(rs[^1], "ActionId") == 1_000_004));
    E2E("WAR_ST / WAR_AoE: Nascent Flash on the marker targets the boss's target",
        new[] { st, aoe }.All(rs => R(rs, "Nascent Flash (tankbuster marker, co-tank)").GetType().GetProperty("TargetSource")!.GetValue(R(rs, "Nascent Flash (tankbuster marker, co-tank)"))?.ToString() == "targetsTarget"));
    var planPath = Path.Combine(examples, "DMU_Mit_WAR.json");
    var planText = File.ReadAllText(planPath);
    var plan = Load(planText, planPath);
    var planSet = Prop<object>(plan, "Set");
    var planRules = RuleList(planSet);
    E2E("DMU_Mit_WAR: layer, zone 1363, replaces Heavy Swing + Overpower", Prop<bool>(planSet, "Layer") && Prop<string>(planSet, "WhenSource").Contains("1363")
        && ((HashSet<uint>)Prop<object>(planSet, "Replaces")).SetEquals([31u, 41u]));
    // Shake It Off before everything it dispels (Damnation 44, Thrill 40, Bloodwhetting 3551); since 2026-11-26 Holmgang,
    // the OT's Defiance and the Wings Sprint come before it. All woven except the pull's Release Defiance and the two last
    // chances (Holmgang for Ultimate Embrace #1, Sprint).
    var sioIx = planRules.IndexOf(R(planRules, "Shake It Off (plan)"));
    var notWoven = new[] { "Release Defiance (OT, until Revolting Ruin III #1)", "Holmgang (Ultimate Embrace #1 alone, last chance)", "Sprint (Wings of Destruction bait, last chance)",
        "Shake It Off (Light of Judgment #2, MT, last chance)" };
    E2E("DMU_Mit_WAR: Damnation through Vengeance's hook, Bloodwhetting through Raw Intuition's, Nascent Flash on the other tank, Shake It Off before what it dispels",
        Hooked(planRules, "Damnation (buster)", 44) && Hooked(planRules, "Damnation (buster, one)", 44) && Hooked(planRules, "Bloodwhetting (buster)", 3551)
        && R(planRules, "Nascent Flash (other tank's buster)").GetType().GetProperty("TargetSource")!.GetValue(R(planRules, "Nascent Flash (other tank's buster)"))?.ToString() == "tank"
        && Prop<uint>(planRules[sioIx], "ActionId") == 7388 && planRules.Take(sioIx).All(r => Prop<uint>(r, "ActionId") is 43 or 48 or 3)
        && planRules.Where(r => Prop<uint>(r, "ActionId") is 44 or 40 or 3551).All(r => planRules.IndexOf(r) > sioIx)
        && planRules.Where(r => !notWoven.Contains(Prop<string>(r, "Name"))).All(r => Prop<bool>(r, "Weave"))
        && notWoven.All(n => !Prop<bool>(R(planRules, n), "Weave")));
    // Shake It Off dispels Damnation / Thrill / Bloodwhetting: those wait while it is due (sioFirst); it waits while they are up.
    E2E("DMU_Mit_WAR: Damnation, Thrill and Bloodwhetting wait for a due Shake It Off; Shake It Off waits while they are up",
        planRules.Where(r => Prop<uint>(r, "ActionId") is 44 or 40 or 3551).All(r => Prop<string>(r, "WhenSource").Contains("!sioFirst"))
        && Prop<string>(R(planRules, "Shake It Off (plan)"), "WhenSource").Contains("!dispellable"));
    E2E("DMU_Mit_WAR: no healing in the Accretions (Bloodwhetting, Thrill, Nascent Flash, Shake It Off)",
        planRules.Where(r => Prop<uint>(r, "ActionId") is 40 or 3551 or 16464).All(r => Prop<string>(r, "WhenSource").Contains("!noHeal"))
        && File.ReadAllText(planPath).Contains("\"sioWhen\": \"optSheetMit && if(ot, otSio, mtSio) && !noHeal\""));
    var manual = new uint[] { 43, 7533, 7537, 3552 }; // Holmgang, Provoke, Shirk, Equilibrium
    // Holmgang (2026-11-26, user: "update DMU_Mit_WAR.json with the same patterns as the other tanks"): only the plan's
    // rules, behind optHolmgang (holmWhen; on by default since 2026-11-28, as Superbolide and Hallowed Ground) or optUe1Holmgang
    // (holmUe1, off).
    E2E("WAR files never press Provoke, Shirk or Equilibrium; Holmgang only in DMU_Mit_WAR behind optHolmgang (on) / optUe1Holmgang (off), on you",
        new[] { "WAR_ST.json", "WAR_AoE.json", "DMU_Mit_WAR.json" }.All(f => RuleList(Rules(f)).All(r => !manual.Contains(Prop<uint>(r, "ActionId"))
            || f == "DMU_Mit_WAR.json" && Prop<uint>(r, "ActionId") == 43 && (Prop<string>(r, "WhenSource").StartsWith("holmWhen && noHolm") || Prop<string>(r, "WhenSource").StartsWith("holmUe1 && noHolm"))
               && r.GetType().GetProperty("TargetSource")!.GetValue(r)?.ToString() == "self"))
        && planText.Contains("\"optHolmgang\": \"1\"") && planText.Contains("\"optUe1Holmgang\": \"0\"") && planText.Contains("\"holmWhen\": \"optHolmgang && ("));
    // Onslaught (7386) is a dash: always keep one charge for the user's own gap closes, and only from the hitbox ring.
    var onslaught = new[] { st, aoe, planRules }.SelectMany(rs => rs).Where(r => Prop<uint>(r, "ActionId") == 7386).ToList();
    var warDefs = new[] { "WAR_ST.json", "WAR_AoE.json" }.Select(f => File.ReadAllText(Path.Combine(examples, f))).ToList();
    E2E("WAR: every Onslaught rule requires charges(Onslaught) >= 2 and the hitbox ring, standing still",
        onslaught.Count == 2 && onslaught.All(r => Prop<string>(r, "WhenSource").Contains("onsSafe"))
        && warDefs.All(t => t.Contains("\"onsSafe\": \"optOnslaught && inCombat && hasTarget && distance <= 0 && !moving && stoodStill >= 1 && !justUsed(Onslaught, 1.5) && charges(Onslaught) >= 2\"")));
    E2E("WAR: Primal Rend from range only through optRendAtRange (default 0)",
        new[] { st, aoe }.SelectMany(rs => rs).Where(r => Prop<uint>(r, "ActionId") == 25753 && !Prop<bool>(r, "Hook"))
            .All(r => Prop<string>(r, "WhenSource").Contains("inMelee && !moving") || Prop<string>(r, "WhenSource").StartsWith("optRendAtRange"))
        && warDefs.All(t => t.Contains("\"optRendAtRange\": \"0\"")));
    object Opt(object loaded, string name) => ((IEnumerable)Prop<object>(loaded, "Options")).Cast<object>().First(o => Prop<string>(o, "Name") == name);
    var slot = Opt(plan, "optTankSlot");
    E2E("DMU_Mit_WAR option optTankSlot = 0 (Auto: the BossMod party role, MT if none), labelled, 3 choices", Prop<string>(slot, "Value") == "0" && Prop<string>(slot, "Label") == "Tank slot"
        && ((IEnumerable)Prop<object>(slot, "Choices")).Cast<object>().Count() == 3);
    var withOptions = engine.GetMethod("CompileWithOptions", BindingFlags.NonPublic | BindingFlags.Static)!;
    var ot = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optTankSlot"] = "2" }])!;
    E2E("DMU_Mit_WAR compiles with optTankSlot = 2 (OT)", Errors(ot).Count == 0 && Prop<string>(Opt(ot, "optTankSlot"), "Value") == "2", string.Join(" | ", Errors(ot)));
    // The other tanks' patterns (2026-11-26): the same defines as the Gunbreaker plan where they mean the same thing.
    {
        Dictionary<string, string> Defs(string file) => ((IEnumerable)Prop<object>(Rules(file), "Defines")).Cast<object>()
            .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
        var wd = Defs("DMU_Mit_WAR.json");
        var gd = Defs("DMU_Mit_GNB.json");
        E2E("DMU_Mit_WAR: Defiance as OT, Ultimate Embrace #1 alone beside a Warrior MT, the Wings Sprint, the third Mystery Magic Reprisal and Thunder III #2/#4/#6: the Gunbreaker plan's defines",
            wd["stanceOff"] == gd["stanceOff"] && wd["stanceOn"] == gd["stanceOn"] && wd["ue1Solo"] == gd["ue1Solo"] && wd["wingsSprint"] == gd["wingsSprint"]
            && wd["otMm3Rep"] == gd["otMm3Rep"] && wd["thunderSet"] == gd["thunderSet"] && wd["thunderMit"].StartsWith("thunderSet && ")
            && wd["holmSetA"] == gd["bolideSetA"].Replace("optBolideSet", "optHolmSet") && wd["optOtStance"] == "1" && wd["optWingsSprint"] == "1"
            && Prop<string>(R(planRules, "Release Defiance (OT, until Revolting Ruin III #1)"), "WhenSource") == "stanceOff && buff(Defiance)"
            && Prop<bool>(R(planRules, "Release Defiance (OT, until Revolting Ruin III #1)"), "Hook") && Prop<uint>(R(planRules, "Defiance (OT, before Revolting Ruin III #1)"), "ActionId") == 48);
        // Holmgang's windows: the Gunbreaker plan's Superbolide ones (its status is on you as you press it), Hyperdrive #2 not
        // when it goes on Ultimate Embrace #1 instead; Ultimate Embrace #1's hit is 5.0 s into the cast.
        var bw = gd["bolideWhen"].Replace("optSuperbolide", "optHolmgang").Replace("bolideSetA", "holmSetA").Replace("hdMine && castsSeen(LightOfJudgment) == 2", "!ue1Holm && hdMine && castsSeen(LightOfJudgment) == 2");
        E2E("DMU_Mit_WAR: Holmgang on the Gunbreaker plan's invulnerability windows (not Hyperdrive #2 with Ultimate Embrace #1 alone); Ultimate Embrace #1 1.0-4.6 s, at once from 3.8 s",
            wd["holmWhen"] == bw && wd["holmUe1"].Contains("sinceCast(UltimateEmbrace) >= 1.0 && sinceCast(UltimateEmbrace) < 4.6") && wd["ue1Holm"] == "optUe1Holmgang && !ot"
            && Prop<string>(R(planRules, "Holmgang (Ultimate Embrace #1 alone, last chance)"), "WhenSource") == "holmUe1 && noHolm && sinceCast(UltimateEmbrace) >= 3.8",
            wd["holmWhen"] + " | " + bw);
        // Stem the Flow (4 s) lands 0.6-0.7 s after Bloodwhetting / Nascent Flash: from each window's start it reaches the big
        // Revolting Ruin III hit (+8.4), two Hyperdrive hits (+10.2) and either Thunder III hit (+8.1).
        double St(string define, string anchor)
        {
            var m = System.Text.RegularExpressions.Regex.Match(wd[define], System.Text.RegularExpressions.Regex.Escape($"sinceCast({anchor}) >= ") + @"([0-9.]+)");
            return m.Success ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1;
        }
        // Thunder III since 2026-12-03: by whose hit is first, "if(thFirst, 1.4, 3.6)" (checked with the Thunder III block).
        var (bRr, bHd, nRr, nHd) = (St("bwWhen", "RevoltingRuinIII"), St("bwWhen", "LightOfJudgment"), St("nfWhen", "RevoltingRuinIII"), St("nfWhen", "LightOfJudgment"));
        E2E("DMU_Mit_WAR: Stem the Flow reaches the big Revolting Ruin III hit and two Hyperdrive hits from each window's start; Bloodwhetting on Ultimate Embrace #2, not Wings #2; Wings #2 both tanks",
            bRr + 0.6 + 4 >= 8.4 && bRr + 0.6 <= 5.1 && bHd + 0.6 + 4 >= 10.2 && bHd + 0.6 <= 8.1
            && nRr + 0.7 + 4 >= 8.4 && nRr + 0.7 <= 5.1 && nHd + 0.7 + 4 >= 10.2 && nHd + 0.7 <= 8.1
            && !wd["bwWhen"].Contains("wings2") && wd["bwWhen"].Contains("|| ueCastMine ||") && wd["wings2"] == "castsSeen(WingsOfDestruction) == 2 && enemyCast(WingsOfDestruction)"
            && wd["thrillBig"].Contains("wings2 && sinceCast(WingsOfDestruction) >= 1.8"),
            $"BW {bRr} {bHd}; NF {nRr} {nHd}");
        E2E("DMU_Mit_WAR: Ultimate Embrace #1 alone: no stack as the Holmgang MT or as the OT beside one; Hyperdrive #2 then gets the stack; Rampart and Thrill on Thunder III #2/#6",
            wd["ue1Stack"] == "ue1Win && !ue1Solo && !ue1Holm" && wd["ueCastMine"] == "ueCast && !((ue1Solo || ue1Holm) && castsSeen(UltimateEmbrace) == 1)"
            && wd["hdBig"] == "hd1Mine || ue1Holm && hdMine && castsSeen(LightOfJudgment) == 2"
            && new[] { "bigWin", "damnBig", "thrillBig", "bwWhen" }.All(k => !System.Text.RegularExpressions.Regex.IsMatch(wd[k], "\\b(ue1Win|ueCast|hd1Mine)\\b"))
            && wd["rampBig"].EndsWith("|| thunderPair || thunderPre20") && wd["thrillBig"].EndsWith("|| thunderPair") && wd["thunderPair"] == gd["thunderPair"]);
        var wopts = ((IEnumerable)Prop<object>(plan, "Options")).Cast<object>().ToList();
        E2E("DMU_Mit_WAR.json: 11 options since 2026-11-28 (optHolmgang, optHolmSet, optUe1Holmgang, optOtStance, optMtStance, optWingsSprint)", wopts.Count == 11,
            string.Join(", ", wopts.Select(o => Prop<string>(o, "Name"))));
        foreach (var (o, v) in new[] { ("optHolmgang", "0"), ("optUe1Holmgang", "1"), ("optHolmSet", "2"), ("optOtStance", "0"), ("optMtStance", "0"), ("optWingsSprint", "0") })
            foreach (var slotV in new[] { "1", "2" })
            {
                var c = withOptions.Invoke(null, [planText, planPath, new Dictionary<string, string> { ["optTankSlot"] = slotV, [o] = v }])!;
                E2E($"DMU_Mit_WAR compiles with {o} = {v}, optTankSlot = {slotV}", Errors(c).Count == 0, string.Join(" | ", Errors(c)));
            }
    }
    // Every "opt..." define has an options entry with a label and help.
    foreach (var f in new[] { "WAR_ST.json", "WAR_AoE.json", "DMU_Mit_WAR.json" })
    {
        var loaded = Load(File.ReadAllText(Path.Combine(examples, f)), Path.Combine(examples, f));
        var opts = ((IEnumerable)Prop<object>(loaded, "Options")).Cast<object>().ToList();
        E2E($"{f}: every option labelled with help", opts.Count > 0 && opts.All(o => !string.IsNullOrEmpty(Prop<string>(o, "Help")) && Prop<string>(o, "Label") != Prop<string>(o, "Name")),
            string.Join(", ", opts.Select(o => Prop<string>(o, "Name"))));
    }
}

// ---- White Mage: four modes ----
foreach (var (m, id, aoe, heal, buttons) in new[] {
    ("WHM_ST_CustomRules", 19900, false, false, new uint[] { 119, 127, 3568, 7431, 16533, 25859 }),
    ("WHM_AoE_CustomRules", 19901, true, false, new uint[] { 139, 25860 }),
    ("WHM_STHeal_CustomRules", 19902, false, true, new uint[] { 120 }),
    ("WHM_AoEHeal_CustomRules", 19903, true, true, new uint[] { 124 }) })
{
    E2E($"{m} = {id}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == id && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction({aoe}, {heal})", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([aoe, heal]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's buttons", rep.SequenceEqual(buttons), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
    if (heal) E2E($"{m} is [Retargeted]", Attr(m, "RetargetedAttribute") is not null);
}
E2E("WHM Custom Rules modes have no conflicts and run first", new[] { "WHM_ST_CustomRules", "WHM_AoE_CustomRules", "WHM_STHeal_CustomRules", "WHM_AoEHeal_CustomRules" }.All(m => Attr(m, "ConflictingCombosAttribute") is null)
                                && !Conflicts("WHM_ST_Simple_DPS").Contains("WHM_ST_CustomRules") && !Conflicts("WHM_ST_MainCombo").Contains("WHM_ST_CustomRules") && !Conflicts("WHM_STHeals").Contains("WHM_STHeal_CustomRules") && !Conflicts("WHM_AoEHeals").Contains("WHM_AoEHeal_CustomRules")
                                && (int)Enum.Parse(presetType, "WHM_ST_CustomRules") > (int)Enum.Parse(presetType, "WHM_ST_MainCombo") && (int)Enum.Parse(presetType, "WHM_STHeal_CustomRules") > (int)Enum.Parse(presetType, "WHM_STHeals") && (int)Enum.Parse(presetType, "WHM_AoEHeal_CustomRules") > (int)Enum.Parse(presetType, "WHM_AoEHeals"));
E2E("UI order: WHM Custom Rules between Simple and Advanced", Order("WHM_Simple_AoEHeals") < Order("WHM_ST_CustomRules") && Order("WHM_AoEHeal_CustomRules") < Order("WHM_ST_MainCombo"));
var whmGauge = Prop<IReadOnlyList<string>>(symbolsType.GetMethod("For")!.Invoke(null, ["WHM"])!, "GaugeFields");
E2E("WHM gauge fields", new[] { "Lily", "BloodLily", "LilyTimer" }.All(whmGauge.Contains), string.Join(", ", whmGauge));
E2E("WHM examples embedded", new[] { "WHM_ST_DPS", "WHM_ST_Heal", "WHM_AoE_Heal", "DMU_Mit_WHM" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));

// ---- Astrologian: four modes, the four example files and the plan ----
foreach (var (m, id, aoe, heal, buttons) in new[] {
    ("AST_ST_CustomRules", 1198, false, false, new uint[] { 3596, 3598, 7442, 16555, 25871 }),
    ("AST_AoE_CustomRules", 1199, true, false, new uint[] { 3615, 25872 }),
    ("AST_STHeal_CustomRules", 1200, false, true, new uint[] { 3594 }),
    ("AST_AoEHeal_CustomRules", 1201, true, true, new uint[] { 3600 }) })
{
    E2E($"{m} = {id}, [CustomRulesCombo]", (int)Enum.Parse(presetType, m) == id && Attr(m, "CustomRulesCombo") is not null);
    E2E($"{m} AutoAction({aoe}, {heal})", Attr(m, "AutoActionAttribute")!.ConstructorArguments.Select(a => a.Value).SequenceEqual([aoe, heal]));
    var rep = ((IEnumerable<CustomAttributeTypedArgument>)Attr(m, "ReplaceSkillAttribute")!.ConstructorArguments[0].Value!).Select(a => (uint)a.Value!).ToList();
    E2E($"{m} replaces the Simple mode's buttons", rep.SequenceEqual(buttons), string.Join(",", rep));
    E2E($"{m} combo class is a direct CustomCombo subclass", wrath.GetType($"WrathCombo.CustomRules.{m}")?.BaseType?.Name == "CustomCombo");
    E2E($"{m} UI name", !string.IsNullOrEmpty(res.GetString($"{m}_Name", System.Globalization.CultureInfo.InvariantCulture)));
    if (heal) E2E($"{m} is [Retargeted]", Attr(m, "RetargetedAttribute") is not null);
}
int V(string preset) => (int)Enum.Parse(presetType, preset);
E2E("AST Custom Rules modes have no conflicts and run first", new[] { "AST_ST_CustomRules", "AST_AoE_CustomRules", "AST_STHeal_CustomRules", "AST_AoEHeal_CustomRules" }.All(m => Attr(m, "ConflictingCombosAttribute") is null)
                                && V("AST_ST_CustomRules") > V("AST_ST_Simple_DPS") && V("AST_ST_CustomRules") > V("AST_ST_DPS") && V("AST_AoE_CustomRules") > V("AST_AOE_Simple_DPS") && V("AST_AoE_CustomRules") > V("AST_AOE_DPS")
                                && V("AST_STHeal_CustomRules") > V("AST_Simple_ST_Heals") && V("AST_STHeal_CustomRules") > V("AST_ST_Heals") && V("AST_AoEHeal_CustomRules") > V("AST_Simple_AoE_Heals") && V("AST_AoEHeal_CustomRules") > V("AST_AoE_Heals"));
E2E("UI order: AST Custom Rules between Simple and Advanced", Order("AST_Simple_AoE_Heals") < Order("AST_ST_CustomRules") && Order("AST_AoEHeal_CustomRules") < Order("AST_ST_DPS"));
E2E("AST examples embedded", new[] { "AST_ST_DPS", "AST_AoE_DPS", "AST_ST_Heal", "AST_AoE_Heal", "DMU_Mit_AST", "DUN_AST" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));
{
    var examples = Path.GetDirectoryName(Path.GetFullPath(samPath))!;
    List<object> AstRules(string f) => ((IEnumerable)Prop<object>(Prop<object>(Load(File.ReadAllText(Path.Combine(examples, f)), Path.Combine(examples, f)), "Set"), "Rules")).Cast<object>().ToList();
    string Sig(object r) => string.Join(" | ", new[] { "ActionName", "WhenSource", "TargetSource", "Weave", "Hook" }.Select(n => r.GetType().GetProperty(n)?.GetValue(r)?.ToString() ?? ""));
    var st = AstRules("AST_ST_DPS.json").GroupBy(r => Prop<string>(r, "Name")).ToDictionary(g => g.Key, g => Sig(g.First()));
    var aoeRules = AstRules("AST_AoE_DPS.json");
    var shared = aoeRules.Where(r => st.ContainsKey(Prop<string>(r, "Name"))).ToList();
    var differ = shared.Where(r => st[Prop<string>(r, "Name")] != Sig(r)).Select(r => Prop<string>(r, "Name")).ToList();
    // AST_AoE_DPS.json copies the single-target file's burst, card, heal and moving rules: every rule both name alike is identical.
    E2E($"AST_AoE_DPS: {shared.Count} rules shared with AST_ST_DPS, all identical", shared.Count >= 40 && differ.Count == 0, string.Join(", ", differ));
    E2E("AST_AoE_DPS spreads Combust with dot(4)", aoeRules.Any(r => Prop<string>(r, "Name") == "Combust (spread on the pack)" && r.GetType().GetProperty("TargetSource")!.GetValue(r) as string == "dot(4)"));

    // 2026-11-01, the five top FFLogs Astrologians (Dancing Mad) against the rules:
    var stRules = AstRules("AST_ST_DPS.json");
    object AR(List<object> rs, string name) => rs.First(r => Prop<string>(r, "Name") == name);
    string When(List<object> rs, string name) => Prop<string>(AR(rs, name), "WhenSource");
    string? Target(List<object> rs, string name) => AR(rs, name).GetType().GetProperty("TargetSource")!.GetValue(AR(rs, name)) as string;
    Dictionary<string, string> AstDefines(string f) => ((IEnumerable)Prop<object>(Prop<object>(Load(File.ReadAllText(Path.Combine(examples, f)), Path.Combine(examples, f)), "Set"), "Defines")).Cast<object>()
        .ToDictionary(d => (string)d.GetType().GetField("Item1")!.GetValue(d)!, d => (string)d.GetType().GetField("Item2")!.GetValue(d)!);
    // The burst goes while the GCD is held for movement too (weave-only, the rules' Divinations came 0.3-5.7 s after theirs).
    var burst = new[] { "Divination", "Play I (The Balance or The Spear) in Divination", "Lightspeed (burst)", "Lord of Crowns", "The Spire before the next draw",
        "The Ewer before the next draw", "The Arrow before the next draw", "The Bole before the next draw", "Lady of Crowns before the next draw", "Draw", "Oracle" };
    var notHeld = burst.Where(n => !When(stRules, n).StartsWith("(canWeave || gcdHeld) && ") || Prop<bool>(AR(stRules, n), "Weave")).ToList();
    E2E("AST_ST_DPS: the burst also while the GCD is held (canWeave || gcdHeld, not weave-only)", notHeld.Count == 0, string.Join(", ", notHeld));
    // Earthly Star where the boss stands (their stars 0-3.5 y from it, healing 7.8-8.0 of 8), where you stand with the option off.
    // 2026-12-18 (user: "hold on the AST is responsible for healing accretions", "just make sure the accretions are removed
    // before they expire without killing anyone"). In the Earthquake model (`run ... --job=ast --eq`, 15 Earthquakes of the
    // user's Dec 15-18 pulls with the rules as the pure healer) the plan as it was cleared both in 9, let one expire in 3 and
    // wiped in 3; as below 13, 0 and 2 (a tank out of the healer's reach on 1 HP; a pull where a DPS held a boss).
    {
        var pl = AstDefines("DMU_Mit_AST.json"); var rs = AstRules("DMU_Mit_AST.json");
        int Ix(string n) => rs.FindIndex(r => Prop<string>(r, "Name") == n);
        E2E("DMU_Mit_AST: Earthquake: Lightspeed through the Accretions, the party healed from the hit ahead of the tanks' GCD heals, the next holder brought up ahead of its turn",
            pl["optEqLightspeed"] == "1" && pl["optEqPartyFirst"] == "1" && pl["optAccPrefill"] == "1"
            && When(rs, "Earthquake: Lightspeed (instant heals through the Accretions)") == "eqLs" && Ix("Earthquake: Lightspeed (instant heals through the Accretions)") < Ix("Earthquake: Stellar Detonation before the Accretions")
            && pl["eqLs"].Contains("sinceCast(Earthquake) >= 4.4") && pl["eqLs"].Contains("!buff(Buffs.Lightspeed) && charges(Lightspeed) >= 1")
            && pl["eqHurt"] == "zone == 1363 && castsSeen(Earthquake) == 1 && sinceCast(Earthquake) >= 7 && sinceCast(Earthquake) < 7.5"
            && pl["partyFirst"] == "optEqPartyFirst && accTopUp && accNoFill && tankHp >= partyFirstTank" && pl["partyFirstTank"] == "35"
            && When(rs, "Earthquake: Helios for the party (ahead of the tanks' GCD heals)").StartsWith("partyFirst && ")
            && Ix("Earthquake: Celestial Intersection on a tank under the Crust line") < Ix("Earthquake: Lady of Crowns for the party (ahead of the tanks' GCD heals)")
            && Ix("Earthquake: Helios for the party (ahead of the tanks' GCD heals)") < Ix("Earthquake: Aspected Benefic on a tank under the Crust line")
            && pl["prefillH"] == "optAccPrefill && accretion && accHUp && accHHp < accPrefillTo && !accGo" && pl["accPrefillTo"] == "45"
            && pl["prefillO"] == "optAccPrefill && accretion && !accHUp && accOUp && accOHp < accPrefillTo && !accGo && partyWith(3372) == 0"
            && Target(rs, "Earthquake: Benefic II on the healer's holder ahead of its turn") == "self 1604, healer 1604" && Target(rs, "Earthquake: Benefic II on the DPS's holder ahead of its turn") == "dps 1604",
            pl["eqLs"]);
        // 2026-12-30 (the user's 13:59 wipe: "AUDIT THE LAST AST PULL AND IDENTIFY WHAT HAPPENED", "now optimize it", "finish
        // optimizing"). The model above dropped the party to 1 HP at the action's line (+5.0); every log drops at +7.05, with
        // the Accretions. Corrected (and Macrocosmos compiling the drop, the tanks taking their logged share of a pulse), the
        // Dec 18 plan left 14 of 40 Earthquakes clean (16 wipes, 7 run out), and live it took the user's own Accretion off
        // with the party at 23-39% on the "Macrocosmos has 7 s left" last call. As below: 35 clean, 1 wipe and 1 run out (both
        // pulls with one tank alive), 3 logs ended; with the other healer's logged heals free to complete a removal, 34.
        // Microcosmos as the Accretions land; the nearly full holder first; a party heal only onto holders under 50%; the
        // other holder and the lowest non-holder ahead of the tanks' GCD heals; two last calls; helpers to finish the last.
        E2E("DMU_Mit_AST: Earthquake: Microcosmos as everyone drops to 1 HP (an option, first of the Earthquake's heals, only while neither holder is near half)",
            pl["optEqMicroDrop"] == "1"
            && pl["microDrop"] == "optEqMicroDrop && castsSeen(Earthquake) == 1 && sinceCast(Earthquake) >= 7.1 && sinceCast(Earthquake) < 30 && buff(Buffs.Macrocosmos) && accretion && partyLost(1604) > 900 && (!accHUp || accHHp < 40) && (!accOUp || accOHp < 40)"
            && When(rs, "Earthquake: Microcosmos as everyone drops to 1 HP") == "microDrop"
            && Ix("Earthquake: Lightspeed (instant heals through the Accretions)") < Ix("Earthquake: Microcosmos as everyone drops to 1 HP")
            && Ix("Earthquake: Microcosmos as everyone drops to 1 HP") < Ix("Earthquake: Essential Dignity on the healer's Accretion")
            && File.ReadAllText(Path.Combine(examples, "DMU_Mit_AST.json")).Contains("\"optEqMicroDrop\": { \"label\": \"Earthquake: Microcosmos as everyone drops to 1 HP\""),
            pl.GetValueOrDefault("microDrop") ?? "");
        E2E("DMU_Mit_AST: Earthquake: nobody who would die to the pulse is passed over before the real last call, and the tanks' line gives way at +14.5 s",
            pl["accSoftTank"] == "30" && pl["accSoft"] == "castsSeen(Earthquake) == 1 && sinceCast(Earthquake) >= 14.5 && tankHp >= accSoftTank"
            && pl["accOthersSafe"] == "nonTankBelow(optAccSafeHp) <= if(accHUp && accHHp <= optAccSafeHp, 1, 0) + if(accOUp && accOHp <= optAccSafeHp, 1, 0)"
            && Eval("accGo", new() { ["accGo"] = pl["accGo"], ["accretion"] = "1", ["accQuiet"] = "1", ["accPartySafe"] = "0", ["accTanksSafe"] = "1", ["accSoft"] = "1", ["accOthersSafe"] = "0", ["accLate"] = "0", ["macroTooLate"] = "0" }) == 0
            && Eval("accGo", new() { ["accGo"] = pl["accGo"], ["accretion"] = "1", ["accQuiet"] = "1", ["accPartySafe"] = "0", ["accTanksSafe"] = "0", ["accSoft"] = "1", ["accOthersSafe"] = "1", ["accLate"] = "0", ["macroTooLate"] = "0" }) == 1
            && Eval("accGo", new() { ["accGo"] = pl["accGo"], ["accretion"] = "1", ["accQuiet"] = "1", ["accPartySafe"] = "1", ["accTanksSafe"] = "0", ["accSoft"] = "0", ["accOthersSafe"] = "1", ["accLate"] = "0", ["macroTooLate"] = "0" }) == 0
            && Eval("accGo", new() { ["accGo"] = pl["accGo"], ["accretion"] = "1", ["accQuiet"] = "0", ["accPartySafe"] = "1", ["accTanksSafe"] = "1", ["accSoft"] = "1", ["accOthersSafe"] = "1", ["accLate"] = "1", ["macroTooLate"] = "0" }) == 0,
            pl.GetValueOrDefault("accGo") ?? "");
        // Which holder: the healer's, but the DPS's when it is over 85% and the healer's is not; with both over it the healer's.
        double Do(string which, double h, double o, int late = 0) => Eval(which, new() { [which] = pl[which], ["accGo"] = "1", ["accHUp"] = "1", ["accOUp"] = "1", ["accLate"] = $"{late}", ["accHHp"] = $"{h}", ["accOHp"] = $"{o}", ["optAccSafeHp"] = "45", ["accFillLine"] = "85" });
        E2E("DMU_Mit_AST: Earthquake: the nearly full holder comes off first",
            Do("accDoH", 57, 57) == 1 && Do("accDoO", 57, 57) == 0 && Do("accDoH", 60, 93) == 0 && Do("accDoO", 60, 93) == 1
            && Do("accDoH", 90, 93) == 1 && Do("accDoO", 90, 93) == 0 && Do("accDoH", 60, 30) == 0 && Do("accDoO", 60, 30) == 0
            && Do("accDoH", 40, 93) == 0 && Do("accDoO", 40, 93) == 0 && Do("accDoH", 40, 93, 1) == 1 && Do("accDoO", 40, 93, 1) == 0,
            $"{Do("accDoH", 60, 93)} {Do("accDoO", 60, 93)}");
        E2E("DMU_Mit_AST: Earthquake: the DPS's holder and the lowest without an Accretion are healed ahead of the tanks' GCD heals; Benefic II before the regen on a tank under 50%; Celestial Opposition and Swiftcast finish the last",
            Ix("Earthquake: Helios for the party (ahead of the tanks' GCD heals)") < Ix("Earthquake: Benefic II on the DPS's holder (it would not survive the first pulse)")
            && Ix("Earthquake: Benefic II on the DPS's holder (it would not survive the first pulse)") < Ix("Earthquake: Essential Dignity on the lowest without an Accretion (ahead of the tanks' GCD heals)")
            && Ix("Earthquake: Benefic II on the lowest without an Accretion (ahead of the tanks' GCD heals)") < Ix("Earthquake: Aspected Benefic on a tank under the Crust line")
            && Target(rs, "Earthquake: Benefic II on the DPS's holder (it would not survive the first pulse)") == "dps 1604"
            && When(rs, "Earthquake: Benefic II on the DPS's holder (it would not survive the first pulse)").StartsWith("optEqPartyFirst && accretions2 && !accLate && accOHp <= optAccSafeHp && tankHp >= partyFirstTank")
            && Target(rs, "Earthquake: Benefic II on the lowest without an Accretion (ahead of the tanks' GCD heals)") == "lowest !1604"
            && When(rs, "Earthquake: Benefic II on the lowest without an Accretion (ahead of the tanks' GCD heals)").StartsWith("optEqPartyFirst && accTopUp && !accPartySafe && tankHp >= partyFirstTank")
            && When(rs, "Earthquake: Aspected Benefic on a tank under the Crust line") == "crustTank && (tankHp >= 50 || moving && !buff(Buffs.Lightspeed) && !buff(Swiftcast))"
            && When(rs, "Earthquake: Celestial Opposition to finish the last Accretion").StartsWith("(accDoH && !accOUp && accHHp >= 85 || accDoO && accOHp >= 85)")
            && When(rs, "Earthquake: Swiftcast for the Accretion's heal (Lightspeed is over)") == "(accDoH || accDoO) && moving && !buff(Buffs.Lightspeed) && !buff(Swiftcast)"
            && Ix("Earthquake: Benefic II on the DPS's Accretion") < Ix("Earthquake: Celestial Opposition to finish the last Accretion")
            && Ix("Earthquake: Swiftcast for the Accretion's heal (Lightspeed is over)") < Ix("Earthquake: Essential Dignity on a tank under the Crust line"));
        // 2026-12-30 (user: "Ensure that the WHM ruleset isn't exposed to your fucked up timing."). The White Mage's Earthquake
        // keyed on the Accretion status, not on the action's line, but had never been through a model: in the corrected one
        // it left 7 of 40 clean (14 wipes, 15 Accretions run out). Reworked: 30 (28 with the other healer's logged heals
        // free to complete a removal). No cast before the drop; Assize and the Lilies to the party first; Benediction on the
        // first Accretion that is ready; the last holder made ready in the wait; Assize kept, and off while an Accretion is up.
        {
            var wd = AstDefines("DMU_Mit_WHM.json"); var wr = AstRules("DMU_Mit_WHM.json"); var ws = AstDefines("WHM_ST_DPS.json"); var wsr = AstRules("WHM_ST_DPS.json");
            int Wx(string n) => wr.FindIndex(r => Prop<string>(r, "Name") == n);
            E2E("DMU_Mit_WHM: Earthquake: no cast started before the drop, the party's heals ahead of the tanks' GCD heals, no Lily waiting on the Blood Lily",
                wd["eqDropSoon"] == "zone == 1363 && castsSeen(Earthquake) == 1 && sinceCast(Earthquake) >= 4.9 && sinceCast(Earthquake) < 7.4 && !accretion"
                && When(wr, "Earthquake: no new cast before the drop to 1 HP") == "eqDropSoon"
                && Wx("Earthquake: Assize before an Accretion") < Wx("Earthquake: Afflatus Rapture before an Accretion")
                && Wx("Earthquake: Afflatus Rapture before an Accretion") < Wx("Earthquake: Afflatus Solace on a tank under the Crust line")
                && Wx("Earthquake: Medica before an Accretion") < Wx("Earthquake: Afflatus Solace on a tank under the Crust line")
                && When(wr, "Earthquake: Afflatus Rapture before an Accretion") == "accTopUp && accNoFill && gauge(Lily) >= 1"
                && wr.Where(r => Prop<string>(r, "Name").StartsWith("Earthquake: ")).All(r => !Prop<string>(r, "WhenSource").Contains("BloodLily"))
                && Wx("Earthquake: Cure II on a tank under the Crust line (under 50%)") < Wx("Earthquake: Regen on a tank under the Crust line"),
                wd.GetValueOrDefault("eqDropSoon") ?? "");
            E2E("DMU_Mit_WHM: Earthquake: Benediction on the first Accretion ready, two last calls, the last holder made ready in the wait",
                wd["accBene"] == "1" && When(wr, "Earthquake: Benediction on the healer's Accretion") == "accDoH && accBene" && When(wr, "Earthquake: Benediction on the DPS's Accretion") == "accDoO && accBene"
                && wd["accSoftTank"] == "30" && wd["accSoft"] == "castsSeen(Earthquake) == 1 && sinceCast(Earthquake) >= 14.5 && tankHp >= accSoftTank"
                && wd["accLate"] == "castsSeen(Earthquake) == 1 && (accretions2 && sinceCast(Earthquake) >= 16.5 || sinceCast(Earthquake) >= 18.5)"
                && wd["accOthersSafe"] == "nonTankBelow(optAccSafeHp) <= if(accHUp && accHHp <= optAccSafeHp, 1, 0) + if(accOUp && accOHp <= optAccSafeHp, 1, 0)"
                && wd["accLast"] == "accretion && !accretions2 && !accGo" && wd["accLastHp"] == "min(accHHp, accOHp)"
                && wd["accLastSoon"] == "accretion && !accretions2 && partyLost(1604) >= 1.9 && partyLost(1604) < 3.2"
                && Target(wr, "Earthquake: Regen on the last holder ahead of its turn") == "self 1604 !Regen, healer 1604 !Regen, dps 1604 !Regen"
                && When(wr, "Earthquake: Regen on the last holder ahead of its turn") == "accLast && accLastHp < 75"
                && When(wr, "Earthquake: Cure II on the last holder ahead of its turn").StartsWith("accLast && accLastHp < 40 && partyWith(3372) == 0")
                && When(wr, "Earthquake: Swiftcast for the last Accretion's Cure II (no Lily)") == "accretion && !accretions2 && gauge(Lily) == 0 && !buff(Swiftcast)"
                && When(wr, "Earthquake: no new cast before the last Accretion's turn") == "accLastSoon"
                && Wx("Earthquake: no new cast before the last Accretion's turn") == wr.Count - 1,
                wd.GetValueOrDefault("accLate") ?? "");
            E2E("WHM_ST_DPS: Assize off while an Accretion is up and kept for the drop; a Tetragrammaton charge and every Lily kept from the third Thunder III",
                ws["eqAssizeKeep"] == "zone == 1363 && (castsSeen(VacuumWave) >= 1 && sinceCast(VacuumWave) >= 15 && castsSeen(Earthquake) == 0 || eqHold)"
                && When(wsr, "Assize").EndsWith("&& !eqAssizeKeep")
                && ws["eqKeep"] == "zone == 1363 && (castsSeen(ThunderIII) >= 3 && castsSeen(Earthquake) == 0 || eqHold)"
                && ws["eqLilyKeep"] == "zone == 1363 && castsSeen(ThunderIII) >= 3 && castsSeen(Earthquake) == 0 && lily < 3",
                ws.GetValueOrDefault("eqAssizeKeep") ?? "");
        }
        E2E("DMU_Mit_AST: Earthquake: the Macrocosmos last call (when Microcosmos did not go at the drop), an Essential Dignity charge for each Accretion",
            pl["macroLate"] == "7" && pl["macroBlock"] == "2.1" && pl["accFillLine"] == "85"
            && pl["macroEnding"] == "buff(Buffs.Macrocosmos) && buffTime(Buffs.Macrocosmos) < macroLate"
            && pl["macroTooLate"] == "accretions2 && buff(Buffs.Macrocosmos) && buffTime(Buffs.Macrocosmos) < macroBlock"
            && pl["accLate"] == "castsSeen(Earthquake) == 1 && (accretions2 && (sinceCast(Earthquake) >= 16.5 || macroEnding) || sinceCast(Earthquake) >= 18.5)"
            && pl["edSpare"] == "charges(EssentialDignity) > if(accretion && !accretions2, 1, 2)"
            && When(rs, "Earthquake: Essential Dignity on a tank under the Crust line").Contains("edSpare") && When(rs, "Earthquake: Essential Dignity before an Accretion (the lowest without one)").EndsWith("&& edSpare")
            && !pl.ContainsKey("optEqMicro") && !pl.ContainsKey("microPre")
            && pl["eqLsKeep"] == "optEqLightspeed && zone == 1363 && castsSeen(ThunderIII) >= 2 && castsSeen(Earthquake) == 0"
            && new[] { "AST_ST_DPS.json", "AST_AoE_DPS.json" }.All(f => AstDefines(f)["eqLsKeep"] == "zone == 1363 && castsSeen(ThunderIII) >= 2 && castsSeen(Earthquake) == 0" && AstDefines(f)["lsSpendable"].Contains("charges(Lightspeed) >= 2 || !eqLsKeep && (")),
            pl["accLate"]);
    }
    // 2026-12-18 (user: "How much overhealing is lost due to Ixochole and Pneuma firing one after the other?", then "implement"):
    // 48 pairs in the user's Dancing Mad Sage pulls, the second heal about half overheal. Each waits for the other's heal to show.
    foreach (var sgeFile in new[] { "SGE_ST_DPS.json", "SGE_AoE_Heal.json" })
    {
        var rs = AstRules(sgeFile); var df = AstDefines(sgeFile);
        var ixo = rs.Where(r => Prop<uint>(r, "ActionId") == 24299).ToList(); var pn = rs.Where(r => Prop<uint>(r, "ActionId") == 24318).ToList();
        E2E($"{sgeFile}: Ixochole waits 3 s from the start of Pneuma's cast, Pneuma 1.6 s after Ixochole",
            df["pneumaLanding"] == "cd(Pneuma) > 117" && df["ixoLanding"] == "cd(Ixochole) > 28.4"
            && ixo.Count >= 1 && ixo.All(r => Prop<string>(r, "WhenSource").EndsWith("&& !pneumaLanding"))
            && pn.Count >= 1 && pn.All(r => Prop<string>(r, "WhenSource").EndsWith("&& !ixoLanding")),
            string.Join(" | ", ixo.Concat(pn).Select(r => Prop<string>(r, "Name"))));
    }
    // 2026-12-23 (user: "audit the AST pulls and identify why the fuck the tank was dying"; RuleSim scripts/tank_death_audit.py;
    // then "Walking Dead and Holmgang prevent the tank from going below 1 HP. They need to be healed after it expires.").
    // The Dark Knight took the second Hyperdrive on Living Dead in four pulls and sat on 1 to 12% through Walking Dead and Undead
    // Rebirth; an auto-attack fired 0.4 s before Undead Rebirth ran out landed 0.4 s after and killed him. Nothing is healed while
    // a 1 HP floor is up (Holmgang, Walking Dead, Undead Rebirth); the heals go out together in its last optInvulnLead seconds and
    // for 8 s after it, up to optTankRecoverHp.
    foreach (var astDps in new[] { "AST_ST_DPS.json", "AST_AoE_DPS.json" })
    {
        var rs = AstRules(astDps); var df = AstDefines(astDps);
        const string ending = " on a tank whose 1 HP floor is ending";
        int At(string name) => rs.FindIndex(r => Prop<string>(r, "Name") == name);
        E2E($"{astDps}: a tank on a 1 HP floor (Holmgang, Walking Dead, Undead Rebirth) is healed in its last 3 s and for 8 s after, not while it is up",
            df["optInvulnLead"] == "3" && df["optTankRecoverHp"] == "70"
            && df["floorEnding"] == "optInvulnLead > 0 && healIsTank && (healHas(409) && healTime(409) <= optInvulnLead || healHas(811) && healTime(811) <= optInvulnLead || healHas(3255) && healTime(3255) <= optInvulnLead)"
            && df["floorHeal"] == "planZone && inCombat && floorEnding && healHp < optTankRecoverHp"
            && df["floorOut"] == "!tankInvuln && (partyLost(409) < 8 || partyLost(811) < 8 || partyLost(3255) < 8)"
            && df["tankInvuln"] == "tankHas(82) || tankHas(409) || tankHas(810) || tankHas(811) || tankHas(3255) || tankHas(1836)"
            && df["tankDanger"] == "planZone && inCombat && !tankInvuln && (tankHp < optTankDangerHp || floorOut && tankHp < optTankRecoverHp)"
            && df["tankGcd"] == "optTankGcdHeal && tankDanger && (floorOut || charges(EssentialDignity) < 1 && charges(CelestialIntersection) < 1) && !eqRegenHold"
            && df["healNoHeal"].Contains("healHas(409) && healTime(409) > optInvulnLead || healHas(811) && healTime(811) > optInvulnLead || healHas(3255) && healTime(3255) > optInvulnLead")
            && df["urgentHeal"].StartsWith("optTankDignity && (tankDanger || floorHeal) && ")
            && new[] { "Essential Dignity", "Celestial Intersection", "Aspected Benefic", "Benefic II" }.All(n => Target(rs, n + ending) == "heal" && When(rs, n + ending).Contains("floorHeal"))
            && At("Essential Dignity" + ending) < At("Essential Dignity on a tank in danger")
            && At("Aspected Benefic" + ending) < At("Aspected Benefic on a tank in danger")
            && When(rs, "Benefic II on a tank in danger (nothing cheaper left)").StartsWith("(optTankBeneficHp > 0 && tankHp < optTankBeneficHp || floorOut) && tankGcd && tankHas(835)"),
            df["tankDanger"]);
    }
    // 2026-12-18 (user: "address the clipping the the AST ruleset"; RuleSim scripts/ast_clip_audit.py over that day's five pulls:
    // 77 s of 751 late). Moving with nothing instant, the abilities due went out first with the GCD held (0.6 s apiece) and
    // Lightspeed last; and the plan pressed a third ability in the opener's instant GCD. Now Lightspeed / Swiftcast go ahead of
    // every ability but an urgent heal, nothing is held when Combust is the next spell anyway, and the plan's wide windows
    // don't clip when the next spell is instant.
    foreach (var astDps in new[] { "AST_ST_DPS.json", "AST_AoE_DPS.json" })
    {
        var rs = AstRules(astDps); var df = AstDefines(astDps);
        int Ix(string n) => rs.FindIndex(r => Prop<string>(r, "Name") == n);
        var firstOther = rs.FindIndex(r => Prop<string>(r, "Name").StartsWith("Earthly Star (") && !Prop<string>(r, "Name").Contains("countdown"));
        E2E($"{astDps}: Lightspeed and Swiftcast for a move go ahead of the other abilities (not an urgent heal), and nothing is held when Combust is next",
            When(rs, "Lightspeed to move") == "lsMove && !urgentHeal" && When(rs, "Swiftcast to move (ahead of the GCD)") == "swiftMove && !urgentHeal"
            && Ix("Lightspeed to move") == firstOther - 2 && Ix("Swiftcast to move (ahead of the GCD)") == firstOther - 1 && Ix("Oracle") < Ix("Lightspeed to move")
            && df["lsMove"] == "lsSpendable && inCombat && hasTarget && moving && movingTime >= 1 && !instantCast && !dotNext && (canWeave || gcdHeld)"
            && df["swiftMove"] == "optSwiftcastToMove && inCombat && hasTarget && moving && !instantCast && !dotNext && !lsSpendable && !canRaise && !swiftKeep && gcdHeld"
            && df["dotNext"] == "hasTarget && inRange(Combust) && targetHp > 3 && dotDue"
            // An urgent heal only counts while one of the two rules can give it: under the Accretions the spot heal stands down
            // (eqHold), and it must not keep Lightspeed and Swiftcast waiting (found in the 2026-12-18 Accretion audit).
            && df["urgentCharges"] == "if(eqKeep, 2, 1)"
            && df["urgentHeal"] == "optTankDignity && (tankDanger || floorHeal) && (charges(EssentialDignity) >= urgentCharges || charges(CelestialIntersection) >= urgentCharges) || inCombat && healHp < optSpotHealHp && !healNoHeal && (!eqHold || healIsTank) && charges(EssentialDignity) >= urgentCharges"
            && df["gcdHeld"].Contains("!instantCast && !dotToMove && !dotNext || !hasTarget") && Ix("Swiftcast to move") > Ix("Swiftcast to move (ahead of the GCD)"),
            df["lsMove"]);
    }
    {
        var pl = AstDefines("DMU_Mit_AST.json");
        E2E("DMU_Mit_AST: the wide windows (Revolting Ruin III, Ultimate Embrace, early in the first Mystery Magic's and the last towers' Sun Sign) don't clip when the next spell is instant",
            pl["instantNext"] == "buff(Buffs.Lightspeed) || buff(Swiftcast)"
            && pl["beforeWide"] == "rr3Veil || rr3Benison || ueBusters || sunMm1 && sinceCast(MysteryMagic) < 2.6 || sunTowers7 && sinceCast(AllThingsEnding) < 2.2"
            && pl["beforeShort"] == "sunMm1 || sunTight || sunTowers7 || cuWings || cuRepeater || wingsVeil || wingsBenison || thunderBusters || orchestraBusters"
            && pl["beforeCast"] == "!casting && remainingGcd < 0.6 && (beforeWide && !instantNext || beforeShort && !(beforeWide && instantNext))"
            && pl["planSlot"] == "canWeave || gcdHeld || beforeCast");
    }
    // 2026-12-18 (user: "an option to place Earthly Star either at my location, the target's location, or the midway point"):
    // optStarOnTarget is a three-way choice (0 you, 1 the target, 2 midway: the `midway` target kind), 1 still the default.
    E2E("AST_ST_DPS: Earthly Star on the enemy (optStarOnTarget 1), midway to it (2), where you stand (0)",
        Target(stRules, "Earthly Star (on cooldown)") == "enemy, self" && When(stRules, "Earthly Star (on cooldown)").Contains("&& optStarOnTarget == 1 &&")
        && Target(stRules, "Earthly Star (on cooldown, midway to your target)") == "midway, self" && When(stRules, "Earthly Star (on cooldown, midway to your target)").Contains("&& optStarOnTarget == 2 && inCombat && hasTarget && distance <= 25 && !starKeep")
        && Target(stRules, "Earthly Star (on cooldown, where you stand)") == "self" && When(stRules, "Earthly Star (on cooldown, where you stand)").Contains("&& !optStarOnTarget &&")
        && Target(stRules, "Earthly Star on the countdown") == "enemy, self" && When(stRules, "Earthly Star on the countdown").Contains("optStarOnTarget == 1")
        && Target(stRules, "Earthly Star on the countdown (midway to your target)") == "midway, self" && When(stRules, "Earthly Star on the countdown (midway to your target)").Contains("optStarOnTarget == 2")
        && Target(stRules, "Earthly Star on the countdown (where you stand)") == "self"
        && AstDefines("AST_ST_DPS.json")["optStarOnTarget"] == "1");
    E2E("AST_AoE_DPS: the pack's Earthly Star on the enemy too",
        Target(aoeRules, "Earthly Star (a gathered pack, or on cooldown in boss fights)") == "enemy, self"
        && Target(aoeRules, "Earthly Star (a gathered pack, or on cooldown in boss fights; where you stand)") == "self");
    // A charged star goes off inside Divination when it would go off by itself in its last second or after it.
    var inBurst = When(stRules, "Stellar Detonation (charged, before Divination runs out)");
    E2E("AST_ST_DPS: Stellar Detonation inside Divination (optStarInBurst)", inBurst.Contains("optStarInBurst && ") && inBurst.Contains("buff(GiantDominance) && divUp && buffTime(GiantDominance) > buffTime(Buffs.Divination) - 1")
        && inBurst.EndsWith("&& !eqHold") && AstDefines("AST_ST_DPS.json")["optStarInBurst"] == "1", inBurst);
    // Dancing Mad Phase 3: the star is placed until 7 s after the second Decisive Battle (charged by the plan's pre-Accretion
    // detonation at Earthquake + 5.2, Earthquake being 12.3 s after it); the top five placed theirs 0.8 s before to 4.1 s after.
    var stDef = AstDefines("AST_ST_DPS.json");
    E2E("AST_ST_DPS: Phase 3 star held from the second Decisive Battle + 7 s", stDef["starKeep"] == "zone == 1363 && castsSeen(TheDecisiveBattle) >= 2 && sinceCast(TheDecisiveBattle) >= 7 && castsSeen(Earthquake) == 0 || eqHold"
        && 7 + 10 <= 12.26 + 5.2, stDef["starKeep"]);
    // DMU_Mit_AST: no cast starts in the 1.5 s before the Ultima Repeaters' 1.4 s Collective Unconscious window (a cast from
    // +2.8 s covered it in the fourth one's replay).
    var planDef = AstDefines("DMU_Mit_AST.json");
    E2E("DMU_Mit_AST: Ultima Repeater Collective Unconscious look-ahead", planDef["cuRepeaterSoon"].Contains("sinceCast(UltimaRepeater) >= 1.5 && sinceCast(UltimaRepeater) < 3")
        && planDef["cuRepeater"].Contains("sinceCast(UltimaRepeater) >= 3 &&") && planDef["mitSoon"].Contains("|| cuRepeaterSoon && cd(CollectiveUnconscious) < 3)"), planDef["mitSoon"]);
    // Earthquake: Microcosmos heals the last Accretion once the first removal's vulnerability (3372) is gone and 3.5 s have
    // passed (four of the five removed the second so, 4.0-7.2 s after the first); never while two are up.
    var planRules = AstRules("DMU_Mit_AST.json");
    var lastAcc = planDef["microLastAcc"];
    E2E("DMU_Mit_AST: Microcosmos for the last Accretion, safe from the first removal", lastAcc.Contains("buff(Buffs.Macrocosmos) && accretion && !accretions2 && accGo && partyLost(1604) >= 3.5")
        && Prop<string>(AR(planRules, "Earthquake: Microcosmos for the last Accretion"), "ActionName") == "Macrocosmos"
        && planRules.FindIndex(r => Prop<string>(r, "Name") == "Earthquake: Microcosmos for the last Accretion") < planRules.FindIndex(r => Prop<string>(r, "Name") == "Sun Sign (plan, last chance)"), lastAcc);
    // Earthquake's Macrocosmos from 2.6 s into the cast (its own heal at +17.6 or later, past that Microcosmos window; from 1 s
    // it fell on the last holder 2.3 s after the first removal in one of the user's pulls), and no GCD from 1.1 s so its
    // window (1.8 s, shorter than a GCD) is never covered; the hold is a Wait, not an instant Combust III (its GCD ran past it).
    var hold = AR(planRules, "Hold the GCD (the Earthquake Macrocosmos is due)");
    E2E("DMU_Mit_AST: Earthquake Macrocosmos from +2.6 s, the GCD held from +1.1 s", planDef["macroEq"].Contains("sinceCast(Earthquake) >= 2.6 && sinceCast(Earthquake) < 4.4")
        && planDef["macroEqSoon"].Contains("sinceCast(Earthquake) >= 1.1 && sinceCast(Earthquake) < 2.6") && Prop<uint>(hold, "ActionId") == 1000004
        && Prop<string>(hold, "WhenSource") == "macroEqSoon && !casting && remainingGcd < 0.6" && 2.6 + 15 >= 14.1 + 3.5, planDef["macroEq"]);    // Every level: no level gate, spells by their hooked base form.
    // DUN_AST.json (2026-11-03): the dungeon layer on both DPS buttons, only where `dungeon` is 1 (never Dancing Mad, raids,
    // trials or alliance raids); tank heals at the user's own hand-pressed thresholds, each behind its option, never on an
    // invulnerable tank.
    {
        var dunPath = Path.Combine(examples, "DUN_AST.json");
        var dunSet = Prop<object>(Load(File.ReadAllText(dunPath), dunPath), "Set");
        var dunRules = AstRules("DUN_AST.json");
        var dunDef = AstDefines("DUN_AST.json");
        var replaces = ((IEnumerable<string>)dunSet.GetType().GetProperty("ReplacesNames")!.GetValue(dunSet)!).ToHashSet();
        var invuln = new[] { "!82", "!409", "!810", "!811", "!3255", "!1836" };
        var badRules = dunRules.Where(r => !Prop<string>(r, "WhenSource").Contains("tankUp") || !System.Text.RegularExpressions.Regex.IsMatch(Prop<string>(r, "WhenSource"), @"optDun\w+ > 0")
            || r.GetType().GetProperty("TargetSource")!.GetValue(r) is string ts && !invuln.All(ts.Contains)).Select(r => Prop<string>(r, "Name")).ToList();
        E2E("DUN_AST: a layer on both DPS buttons, only in dungeons; every rule behind its option, tank alive and not invulnerable",
            Prop<bool>(dunSet, "Layer") && Prop<string>(dunSet, "WhenSource") == "dungeon && inCombat"
            && new[] { "Malefic", "FallMalefic", "Gravity", "Gravity2" }.All(replaces.Contains) && dunRules.Count == 9 && badRules.Count == 0
            && dunDef["optDunExaltationHp"] == "90" && dunDef["optDunIntersectionHp"] == "95" && dunDef["optDunDignityHp"] == "70"
            && dunDef["optDunAoeHealHp"] == "65" && dunDef["optDunRegenHp"] == "80" && dunDef["optDunPullRegen"] == "1" && dunDef["optDunSynastry"] == "1"
            && dunDef["tankUp"] == "tankHp > 0 && !tankInvuln",
            string.Join(", ", badRules));
        // 2026-11-04, from the top five Mistwake Astrologians (RuleSim scripts/ast_patterns.py): Intersection at 95, Dignity at
        // 70, and Aspected Benefic on the tank in the first 5 s of combat.
        // 2026-11-06: Synastry woven right before the hurt-tank Aspected Benefic (same HP line, no regen yet), never before the
        // pull-start one.
        var syn = AR(dunRules, "Synastry on the tank (its Aspected Benefic follows)");
        E2E("DUN_AST: Synastry on the tank just before its hurt-tank Aspected Benefic", Prop<uint>(syn, "ActionId") == 3612
            && dunRules.IndexOf(syn) + 1 == dunRules.IndexOf(AR(dunRules, "Aspected Benefic regen on the tank"))
            && Prop<string>(syn, "WhenSource") == "(weave) && optDunSynastry > 0 && optDunRegenHp > 0 && tankUp && tankHp < optDunRegenHp && !tankHas(835) && !casting");
        var pull = AR(dunRules, "Aspected Benefic on the tank (pull start)");
        E2E("DUN_AST: Aspected Benefic on the tank as a pull starts, no regen from you", Prop<string>(pull, "WhenSource")
            == "optDunPullRegen > 0 && combatTime < 5 && tankUp && !tankHas(835) && !casting", Prop<string>(pull, "WhenSource"));
    }
    // 2026-11-04, from the top five Mistwake Astrologians: outside Dancing Mad, Neutral Sect into a raidwide whatever the HP (for
    // Sun Sign), Horoscope into a raidwide and read once the party is hurt, and trash Macrocosmos inside Divination.
    foreach (var f in new[] { "AST_ST_DPS.json", "AST_AoE_DPS.json" })
    {
        var rs = AstRules(f);
        var ns = Prop<string>(AR(rs, "Neutral Sect into a raidwide (for Sun Sign)"), "WhenSource");
        var hs = Prop<string>(AR(rs, "Horoscope into a raidwide"), "WhenSource");
        var hr = Prop<string>(AR(rs, "Horoscope (read after a raidwide)"), "WhenSource");
        E2E($"{f}: Neutral Sect and Horoscope into raidwides, outside Dancing Mad, whatever the party's HP",
            ns.Contains("!planZone") && ns.Contains("raidwideIn < 10") && !ns.Contains("partyAvgHp")
            && hs.Contains("!planZone") && hs.Contains("raidwideIn < 10") && hs.Contains("hook(Horoscope) == id(Horoscope)")
            && hr.Contains("!planZone") && hr.Contains("buff(Buffs.Horoscope)") && hr.Contains("partyAvgHp < optOppositionHp"), $"{ns} | {hs} | {hr}");
    }
    // 2026-11-08: Ultimate Embrace's mitigation waits 0.6 s into the cast, as Revolting Ruin III's does (pressed 0.1-0.2 s in,
    // Aquaveil went to the White Mage: 3 of the 6 first Ultimate Embraces on 2026-10-29).
    // The Sage's first four tankbusters (2026-11-08, user): Taurochole between Revolting Ruin III #1's hits and after Hyperdrive #1's
    // first hit; nothing spent on Revolting Ruin III #2 or Hyperdrive #2 (invulnerabilities).
    {
        var sg = AstDefines("SGE_ST_DPS.json"); var sr = AstRules("SGE_ST_DPS.json");
        string Sw(string n) => Prop<string>(AR(sr, n), "WhenSource");
        E2E("SGE_ST_DPS: Taurochole between Revolting Ruin III #1's hits, after Hyperdrive #1's first; not on Revolting Ruin III #2",
            sg["busterRuin"].Contains("castsSeen(RevoltingRuinIII) == 1") && sg["busterOnTt"].Contains("!ruin2Now")
            && sg["ruin1Tauro"].Contains("sinceCast(RevoltingRuinIII) >= 5.5 && sinceCast(RevoltingRuinIII) < 7.5") && sg["hd1Tauro"].Contains("sinceCast(LightOfJudgment) >= 8.5 && sinceCast(LightOfJudgment) < 11.6")
            && Sw("Taurochole on Revolting Ruin III's tank (between the first cast's hits)").StartsWith("ruin1Tauro && gall >= 1")
            && Sw("Taurochole on Hyperdrive's tank (the first, after its first hit)").StartsWith("hd1Tauro && gall >= 1")
            && Sw("Taurochole on the boss's target before a tankbuster").Contains("!ruin1Now")
            && !sr.Any(r => Prop<string>(r, "Name") == "Taurochole on Revolting Ruin III's tank"));
    }
    // The White Mage and Astrologian plans follow the same four-buster assignment (2026-11-08): Revolting Ruin III #1 and Hyperdrive #1.
    foreach (var f in new[] { "DMU_Mit_WHM.json", "DMU_Mit_AST.json" })
    {
        var pl = AstDefines(f);
        E2E($"{f}: tank mitigation on Revolting Ruin III #1 and Hyperdrive #1 only (the second of each is an invulnerability)",
            pl["rr3Veil"].Contains("castsSeen(RevoltingRuinIII) == 1") && pl["rr3Benison"].StartsWith("castsSeen(RevoltingRuinIII) == 1 &&")
            && pl["hyperdrive"].StartsWith("castsSeen(LightOfJudgment) == 1 &&"));
    }
    E2E("DMU_Mit_WHM: the Hyperdrive #1 option is gone (always on)", !AstDefines("DMU_Mit_WHM.json").ContainsKey("optHyperdrive1Benison"));
    // 2026-12-30 (user: "Audit the pulls where i was AST and identify preventable deaths", then "Do it."; scripts/
    // party_death_audit.py): the two causes still open. Helios Conjunction waited for five players under 40% (13:18 on
    // 2026-12-18: nothing party-wide for 15 s, the Trap and Gravity III killed two), and nothing pressed Microcosmos after a
    // planned hit outside the Earthquake (13:21: Gravitas left three DPS on 7%, Vitrophyre killed them 8 s before the heal).
    foreach (var astDps in new[] { "AST_ST_DPS.json", "AST_AoE_DPS.json" })
    {
        var rs = AstRules(astDps); var df = AstDefines(astDps);
        int At(string name) => rs.FindIndex(r => Prop<string>(r, "Name") == name);
        E2E($"{astDps}: Dancing Mad top-up (3 DPS or healers under 85%: the party abilities; under 70%: Helios Conjunction, Swiftcast for it on the move; one under 70%: Essential Dignity with two charges)",
            df["optTopUpHp"] == "85" && df["optTopUpGcdHp"] == "70" && df["optTopUpHurt"] == "3" && df["optTopUpOneHp"] == "70"
            && df["topUp"] == "planZone && inCombat && optTopUpHurt > 0 && nonTankBelow(optTopUpHp) >= min(optTopUpHurt, partyAlive) && !eqRegenHold"
            && df["topUpGcd"] == "planZone && inCombat && optTopUpHurt > 0 && nonTankBelow(optTopUpGcdHp) >= min(optTopUpHurt, partyAlive) && !eqRegenHold"
            && df["topUpDeep"] == "topUpGcd && nonTankBelow(optTopUpGcdHp - 20) >= min(optTopUpHurt, partyAlive)"
            && df["topUpOne"] == "planZone && inCombat && optTopUpOneHp > 0 && !topUpGcd && nonTankHp < optTopUpOneHp && !eqRegenHold"
            && When(rs, "Helios Conjunction (Dancing Mad: the party isn't full)") == "topUpGcd && !partyRegen && (!moving || instantCast)"
            && When(rs, "Helios (Dancing Mad: the party is low, the regen is running)") == "topUpDeep && partyRegen && (!moving || instantCast)"
            && Target(rs, "Essential Dignity (Dancing Mad: a DPS or healer left low)") == "nontank !82 !409 !810 !1836"
            && When(rs, "Essential Dignity (Dancing Mad: a DPS or healer left low)").Contains("topUpOne && charges(EssentialDignity) >= 2")
            && rs.All(r => !Prop<string>(r, "Name").StartsWith("Aspected Benefic (Dancing Mad") && !Prop<string>(r, "Name").StartsWith("Benefic II (Dancing Mad"))
            && new[] { "Lady of Crowns (party hurt)", "Celestial Opposition (party hurt)", "Stellar Detonation (charged, party hurt)", "Horoscope (read)" }.All(n => When(rs, n).Contains("|| topUp)"))
            && When(rs, "Swiftcast (Dancing Mad: the party is low and you are moving)").StartsWith("topUpGcd && !partyRegen && moving && !instantCast && !canRaise")
            && When(rs, "Lightspeed (Dancing Mad: the party is low and you are moving)").StartsWith("topUpDeep && !partyRegen && moving")
            && At("Swiftcast (Dancing Mad: the party is low and you are moving)") < At("Lightspeed to move")
            && At("Helios Conjunction (Dancing Mad: the party isn't full)") < At("Helios Conjunction (party low)")
            && At("Essential Dignity (Dancing Mad: a DPS or healer left low)") == At("Essential Dignity (spot heal)") - 1
            // outside Dancing Mad the old lines stand
            && df["optHeliosHp"] == "40" && df["optHeliosHurt"] == "5", df["topUpGcd"]);
    }
    {
        var pr = AstRules("DMU_Mit_AST.json"); var pd = AstDefines("DMU_Mit_AST.json");
        int At(string name) => pr.FindIndex(r => Prop<string>(r, "Name") == name);
        E2E("DMU_Mit_AST: Microcosmos once three DPS or healers are under 50% with Macrocosmos up 1.5 s or more, not in the Earthquake",
            pd["optMicroHp"] == "50" && pd["optMicroHurt"] == "3"
            && pd["microLow"] == "optMicroHurt > 0 && buff(Buffs.Macrocosmos) && buffTime(Buffs.Macrocosmos) < 13.5 && nonTankBelow(optMicroHp) >= min(optMicroHurt, partyAlive) && !(castsSeen(Earthquake) == 1 && sinceCast(Earthquake) < 40)"
            && When(pr, "Microcosmos (the planned hit has landed and the party is low)") == "microLow && !casting"
            && At("Microcosmos (the planned hit has landed and the party is low)") == At("Earthquake: Microcosmos for the last Accretion") + 1, pd["microLow"]);
    }
    // 2026-12-29 evening (user: "Identify how the DPS died in the last SGE pull and find a way to prevent it"; scripts/
    // party_death_audit.py): Stomp-a-Mole + Knock Down at 11:41-11:52 takes more than a full bar from everyone within 5 s. The
    // plan only had the sheet's Kerachole: no shield going in, the Ixochole 0.1 s behind the Stomp for want of Addersgall (spent
    // on a tank from the heal button 13 s before), three DPS dead on 69-78% HP.
    {
        const string keep = "zone == 1363 && (castsSeen(SlapHappy) >= 6 && castsSeen(KnockDown) == 0 && sinceCast(SlapHappy) >= 8 || castsSeen(KnockDown) == 1 && sinceCast(KnockDown) < 5)";
        var pr = AstRules("DMU_Mit_SGE.json"); var pd = AstDefines("DMU_Mit_SGE.json");
        var sr = AstRules("SGE_ST_DPS.json"); var sd = AstDefines("SGE_ST_DPS.json");
        var hr = AstRules("SGE_ST_Heal.json"); var hd = AstDefines("SGE_ST_Heal.json");
        int At(string name) => pr.FindIndex(r => Prop<string>(r, "Name") == name);
        E2E("Sage, Stomp-a-Mole + Knock Down: a party shield from the cast's start to the second Knock Down, Ixochole as the first lands (Rhizomata with no Addersgall), the Addersgall kept for it in both button files",
            pd["knockShield"] == "castsSeen(KnockDown) == 1 && sinceCast(KnockDown) >= 0.3 && sinceCast(KnockDown) < 10.3"
            && pd["knockHeal"] == "castsSeen(KnockDown) == 1 && sinceCast(KnockDown) >= 4.9 && sinceCast(KnockDown) < 11.5"
            && pd["shieldsWhen"].EndsWith(" || knockShield") && pd["physisWhen"].StartsWith("knockPhysis || ")
            && When(pr, "Stomp-a-Mole: Ixochole after Knock Down") == "knockHeal && gall >= 1 && partyBelow(90) >= 3"
            && When(pr, "Stomp-a-Mole: Rhizomata for the Ixochole after Knock Down") == "knockHeal && gall == 0 && ready(Ixochole) && partyBelow(90) >= 3"
            && At("Stomp-a-Mole: Rhizomata for the Ixochole after Knock Down") < At("Stomp-a-Mole: Ixochole after Knock Down") && At("Stomp-a-Mole: Ixochole after Knock Down") < At("Kerachole (plan)")
            && sd["stompKeep"] == keep && hd["stompKeep"] == keep
            && sd["gallFree"].EndsWith("&& (!stompKeep || gall >= 3)") && sd["dangerGall"].EndsWith("&& (!stompKeep || gall >= 3)")
            && When(sr, "Rhizomata") == "inCombat && gall == 0 && (!stompKeep || enemyCast(StompAMole) && castsSeen(StompAMole) == 1 && cd(Kerachole) < 3)"
            && When(hr, "Taurochole").EndsWith("&& (!stompKeep || gall >= 3)") && When(hr, "Druochole").EndsWith("&& (!stompKeep || gall >= 3)") && When(hr, "Rhizomata").EndsWith("&& !stompKeep"),
            pd["knockHeal"]);
    }
    // 2026-12-29 (user: "audit the DNC pulls and run variations of the ruleset including the Simple Mode - Single Target to
    // optimize on the final 2min burst of each phase"; `run dnc --final`, scripts/dnc_final_variants.py): the two variants that
    // raised every phase's last burst without costing the pull.
    {
        var rs = AstRules("DNC_ST.json"); var df = AstDefines("DNC_ST.json");
        int At(string name) => rs.FindIndex(r => Prop<string>(r, "Name") == name);
        E2E("DNC_ST: no feather spent in the last 20 s before Technical Step (optFeatherBurstHold), and a wait of up to 0.6 s for Technical Step (optTechWait)",
            df["optFeatherBurstHold"] == "20" && df["optTechWait"] == "0.6"
            && When(rs, "Fan Dance (feathers)").Contains("feathers > if(optFeatherBurstHold > 0 && techIn < optFeatherBurstHold && !holdTech, 4, if(techIn < featherWindow || featherWindow == 0, optFeatherKeep, 0))")
            && When(rs, "Wait for Technical Step") == "optTechWait > 0 && hasTarget && inCombat && !dancing && !holdTech && !tech2Plan && cd(TechnicalStep) > 0 && cd(TechnicalStep) < optTechWait && (buff(StandardFinish) || cd(StandardStep) > 5)"
            && At("Wait for Technical Step") == At("Technical Step") - 1, When(rs, "Wait for Technical Step"));
        // "Address the Esprit gauge capping after the 2nd Light of Judgement": from 80 Esprit Saber Dance goes ahead of Tillana,
        // Finishing Move and Starfall Dance (Dance of the Dawn stays first), and not inside the gauge hold.
        E2E("DNC_ST: Saber Dance ahead of Tillana, Finishing Move and Starfall Dance from 80 Esprit (optEspritOvercap), after Dance of the Dawn",
            df["optEspritOvercap"] == "80" && When(rs, "Saber Dance (Esprit would overcap)") == "optEspritOvercap > 0 && esprit >= optEspritOvercap && !retain"
            && At("Saber Dance (Esprit would overcap)") == At("Tillana") - 1 && At("Dance of the Dawn") < At("Saber Dance (Esprit would overcap)")
            && At("Saber Dance (Esprit would overcap)") < At("Finishing Move") && At("Saber Dance (Esprit would overcap)") < At("Starfall Dance"));
    }
    // 2026-12-29 (user: "Optimize for retaining any gauge or sen consuming damage abilities for all jobs when Kefka is <15% in
    // P1, <=0.1% in P2 and P4"): every job's single-target file holds its gauge and Sen spenders behind `retain` (Phase 1's Kefka
    // under optRetainP1Hp %, or a Dancing Mad boss at 0.1% or less after Phase 1). Paladin has no damage gauge.
    {
        const string retainDef = "zone == 1363 && hasTarget && boss && (optRetainP1Hp > 0 && combatTime < 205 && targetHp > 0 && targetHp < optRetainP1Hp || optRetainFloor && combatTime >= 205 && targetHp <= 0.1)";
        var held = new Dictionary<string, string[]>
        {
            ["DNC_ST.json"] = ["Fan Dance (feathers)", "Dance of the Dawn (expiring)", "Dance of the Dawn", "Saber Dance (burst)", "Saber Dance (Esprit)", "Saber Dance (Esprit would overcap)"],
            ["GNB_ST.json"] = ["Gnashing Fang (standard opener: first in No Mercy)", "Double Down", "Gnashing Fang (in No Mercy)", "Burst Strike (in No Mercy, spare cartridge)", "Gnashing Fang into No Mercy",
                "Gnashing Fang (both charges up)", "Gnashing Fang (standard opener: after the window)", "Burst Strike before No Mercy", "Burst Strike (stall before the Gnashing Fang window)",
                "Burst Strike (cartridges full)", "Burst Strike (Bloodfest ending)", "Gnashing Fang (spare charge and cartridge)", "Burst Strike (spare cartridge)"],
            ["NIN_ST.json"] = ["Bunshin", "Hellfrog / Deathfrog Medium (two enemies)", "Bhavacakra / Zesho Meppo (Kunai's Bane)", "Bhavacakra (Ninki would overcap)", "Zesho Meppo (Higi running out)"],
            ["RDM_ST.json"] = ["Enchanted Riposte (start the combo)"],
            ["RPR_ST.json"] = ["Gluttony", "Blood Stalk / Unveiled Gibbet / Unveiled Gallows", "Enshroud"],
            ["SAM_Lv100_SlowMAL.json"] = ["Senei", "Zanshin", "Shoha", "Shinten", "Midare / Tendo Setsugekka", "Higanbana", "Higanbana (realign)"],
            ["WAR_ST.json"] = ["Inner Chaos", "Fell Cleave (gauge would overcap)", "Fell Cleave (raid buffs)"],
            ["WHM_ST_DPS.json"] = ["Afflatus Misery"],
            ["SGE_ST_DPS.json"] = ["Toxikon (moving)", "Toxikon before a dodge (DMU)", "Toxikon (just stopped, a second step would cancel a cast)", "Toxikon (Addersting capped)"],
            ["AST_ST_DPS.json"] = ["Play I (The Balance or The Spear) in Divination", "Lord of Crowns"],
            ["AST_AoE_DPS.json"] = ["Play I (The Balance or The Spear) in Divination", "Lord of Crowns"],
        };
        var bad = new List<string>();
        foreach (var (hf, names) in held)
        {
            var rs = AstRules(hf); var df = AstDefines(hf);
            if (!df.TryGetValue("retain", out var rd) || rd != retainDef || df.GetValueOrDefault("optRetainP1Hp") != "15" || df.GetValueOrDefault("optRetainFloor") != "1") bad.Add($"{hf}: retain define");
            foreach (var n in names)
            {
                var w = When(rs, n);
                if (!(w.EndsWith("&& !retain") || w.EndsWith("&& (host || !retain)") || w.EndsWith("&& (!retain || drawSoon)") || w.EndsWith("&& (!retain || partyLowestHp <= 85)"))) bad.Add($"{hf}: {n}");
            }
            // nothing else in the file is held: only the listed rules (and NIN's aeolianNext) name it
            var others = rs.Where(r => Prop<string>(r, "WhenSource").Contains("retain") && !names.Contains(Prop<string>(r, "Name"))).Select(r => Prop<string>(r, "Name")).ToList();
            if (others.Count > 0) bad.Add($"{hf}: also {string.Join(", ", others)}");
        }
        E2E("Dancing Mad gauge hold (retain): every job's gauge and Sen spenders wait under 15% in Phase 1 and at 0.1% after it, and nothing else does",
            bad.Count == 0 && AstDefines("NIN_ST.json")["aeolianNext"].StartsWith("!retain && ") && !AstDefines("PLD_ST.json").ContainsKey("retain"), string.Join("; ", bad));
    }
    // 2026-12-28 (user: "audit the WHM pulls and fucking fix the issue with everyone dying"; scripts/party_death_audit.py).
    // The lines of 2026-10-28 (Rapture at 5 under 60%, Medica III at 5 under 40%) kept the party alive, not full: Spell-in-Waiting's
    // 4-and-4 hits never tripped them, a Dancer on 68% took the next hit (72%) and the pull wiped. In Dancing Mad the party is now
    // healed up between hits (3 DPS or healers under 85%), and one left low is healed alone; DPS and healers only (nonTankHp,
    // nonTankBelow, the nontank target: a lower tank hid her from the heal target).
    {
        var rs = AstRules("WHM_ST_DPS.json"); var df = AstDefines("WHM_ST_DPS.json");
        int At(string name) => rs.FindIndex(r => Prop<string>(r, "Name") == name);
        E2E("WHM_ST_DPS: Dancing Mad top-up (3 DPS or healers under 85%: Rapture, else Medica III; one under 80%: Solace, Tetragrammaton, Cure II), ahead of the damage GCDs",
            df["optTopUpHp"] == "85" && df["optTopUpHurt"] == "3" && df["optTopUpOneHp"] == "80"
            && df["topUp"] == "planZone && inCombat && optTopUpHurt > 0 && nonTankBelow(optTopUpHp) >= min(optTopUpHurt, partyAlive) && !eqHold"
            && df["topUpDeep"] == "nonTankBelow(optTopUpHp - 20) >= min(optTopUpHurt, partyAlive)"
            && df["topUpOne"] == "planZone && inCombat && optTopUpOneHp > 0 && !topUp && nonTankHp < optTopUpOneHp && !eqHold"
            && When(rs, "Afflatus Rapture (Dancing Mad: the party isn't full)") == "topUp && topUpLily && blood < 3"
            && When(rs, "Medica III (Dancing Mad: the party isn't full, no Lily)") == "topUp && !(topUpLily && blood < 3) && (!moving || buff(Swiftcast)) && (!partyRegen || topUpDeep)"
            && new[] { "Afflatus Solace (Dancing Mad: a DPS or healer left low)", "Tetragrammaton (Dancing Mad: a DPS or healer left low, no Lily)", "Cure II (Dancing Mad: a DPS or healer left low, nothing cheaper)" }
                .All(n => Target(rs, n) == "nontank !82 !409 !810 !1836" && When(rs, n).Contains("topUpOne"))
            && At("Afflatus Misery (Blood Lily full, the party needs the Lilies)") < At("Afflatus Rapture (Dancing Mad: the party isn't full)")
            && At("Cure II (Dancing Mad: a DPS or healer left low, nothing cheaper)") < At("Glare IV") && At("Afflatus Rapture (Dancing Mad: the party isn't full)") > At("Cure II on a tank in danger (nothing cheaper left)")
            // outside Dancing Mad the old lines stand
            && df["optRaptureHp"] == "60" && df["optRaptureHurt"] == "5" && df["optMedicaHp"] == "40" && df["optMedicaHurt"] == "5",
            df["topUp"]);
        // 2026-12-28 (user: "where does the fucking mit sheet say to put it?", "is LoJ survivable without it?", "move it."): Phase 1's
        // second Plenary goes on the second Double-Trouble Trap and Gravity III; the first is pressed before the Light of Judgment
        // bar so that it is back (the Trap hits 55.6 s after that Light of Judgment does).
        var wp = AstDefines("DMU_Mit_WHM.json");
        E2E("DMU_Mit_WHM: Plenary early for Light of Judgment 1, then on the second Double-Trouble Trap (the second Light of Judgment only as a fallback)",
            wp["loj1Early"] == "castsSeen(MysteryMagic) == 2 && castsSeen(LightOfJudgment) == 0 && sinceCast(MysteryMagic) >= 5.0 && sinceCast(MysteryMagic) < 7.6"
            && wp["dtt2"] == "castsSeen(RevoltingRuinIII) == 2 && castsSeen(LightOfJudgment) == 1 && sinceCast(RevoltingRuinIII) >= 20.5 && sinceCast(RevoltingRuinIII) < 26.5"
            && wp["plenaryWhen"].StartsWith("loj1Early || loj1 || dtt2 || loj2 || forsaken1 ||") && wp["shortMit"].StartsWith("(loj1Early || loj1 || dtt2 || loj2 || forsaken1) && ready(PlenaryIndulgence)"),
            wp["plenaryWhen"]);
        E2E("nontank target kind", RuleTargets.TryParseKind("nontank", out var ntKind) && ntKind == RuleTarget.NonTank && RuleTargets.Names.Contains("nontank"));
    }
    // 2026-12-30 (user: "Update the healer rulesets to pull the MT OT retargets based on the bossmodreborn configured party
    // roles."): the `mt` and `ot` target kinds are the tanks BossMod's party roles name (nobody when it has none, so the old
    // pick stays as the fallback), and the healer rules that mean one tank in particular ask for it first: the main tank
    // for Kardia, the countdown shields, cards and Celestial Intersection, the lone Divine Benison / Celestial Intersection
    // / Aquaveil / Exaltation outside the plans, the first Revolting Ruin III (behind the cast's own target) and Phase 2's Haima; the off tank for the first
    // Hyperdrive when the boss's target isn't known and Phase 2's Taurochole. Rules that follow HP, the boss's target or the
    // cast's own target are as they were.
    {
        const string inv = " !82 !409 !810 !811 !3255 !1836";
        E2E("mt and ot target kinds", RuleTargets.TryParseKind("mt", out var mtKind) && mtKind == RuleTarget.MainTank
            && RuleTargets.TryParseKind("OT", out var otKind) && otKind == RuleTarget.OffTank
            && RuleTargets.TryParseKind("maintank", out mtKind) && mtKind == RuleTarget.MainTank && RuleTargets.TryParseKind("offtank", out otKind) && otKind == RuleTarget.OffTank
            && RuleTargets.Names.Contains("tank, mt, ot,"));
        var roleOk = RuleTargets.TryParse("mouseover, mt !shield, tank !shield", new FakeSymbols([], [], []), out var roleSpecs, out var roleErr);
        E2E("mt takes filters and a fallback", roleOk && roleSpecs.Length == 3 && roleSpecs[1].Kind == RuleTarget.MainTank && roleSpecs[1].Filters is [{ Negate: true, AnyShield: true }]
            && roleSpecs[2].Kind == RuleTarget.Tank, roleErr ?? "");
        string Tg(string file, string rule)
        {
            var text = File.ReadAllText(Path.Combine(examples, file));
            var i = text.IndexOf("\"name\": \"" + rule + "\"");
            if (i < 0) return "(no such rule)";
            var j = text.IndexOf("\"target\": \"", i) + 11;
            return j < 11 || j > text.IndexOf('}', i) ? "(no target)" : text[j..text.IndexOf('"', j)];
        }
        var want = new (string File, string Rule, string Target)[]
        {
            ("SGE_ST_DPS.json", "Kardia on a tank", "mt, tank"), ("SGE_AoE_DPS.json", "Kardia on a tank", "mt, tank"), ("SGE_ST_Heal.json", "Kardia on a tank", "mt, tank"),
            ("SGE_ST_DPS.json", "Pre-pull Eukrasian Diagnosis on a tank", "mouseover, mt !shield, tank !shield"),
            ("SGE_ST_DPS.json", "Haima on Revolting Ruin III's tank", $"castTarget(RevoltingRuinIII) !Haima !Panhaima{inv}, mt !Haima !Panhaima{inv}, tank Kardion !Haima !Panhaima{inv}"),
            ("SGE_ST_DPS.json", "Krasis on Revolting Ruin III's tank", $"castTarget(RevoltingRuinIII){inv}, mt{inv}, tank Kardion{inv}"),
            ("SGE_ST_DPS.json", "Taurochole on Hyperdrive's tank (the first, after its first hit)", $"tt{inv}, ot{inv}, tank{inv}"),
            ("WHM_ST_DPS.json", "Aquaveil for a tankbuster", $"mt{inv}, tank{inv}"), ("WHM_ST_Heal.json", "Aquaveil for a tankbuster", $"mt{inv}, tank{inv}"),
            ("WHM_ST_DPS.json", "Divine Benison on the tank", $"mt !DivineBenison{inv}, tank !DivineBenison{inv}, heal !DivineBenison{inv}"),
            ("WHM_ST_Heal.json", "Divine Benison", $"mt !DivineBenison{inv}, tank !DivineBenison{inv}, heal !DivineBenison{inv}"),
            ("DMU_Mit_WHM.json", "Divine Benison on Hyperdrive's tank (boss target unknown)", $"ot !DivineBenison{inv}, tank !DivineBenison{inv}"),
            ("AST_ST_DPS.json", "The Spire on a tank (countdown)", "mouseover !3892, mt !3892, tank !3892"),
            ("AST_ST_DPS.json", "The Arrow on a tank (countdown)", "mouseover !3888, mt !3888, tank !3888"),
            ("AST_ST_DPS.json", "Celestial Intersection on a tank (countdown)", "mt !1889, tank !1889"),
            ("AST_ST_DPS.json", "Celestial Intersection on the tank", $"mt !1889{inv}, tank !1889{inv}, heal !1889"),
            ("AST_AoE_DPS.json", "Celestial Intersection on the tank", $"mt !1889{inv}, tank !1889{inv}, heal !1889"),
            ("AST_ST_DPS.json", "Exaltation for a tankbuster", $"mt{inv}, tank{inv}"), ("AST_AoE_DPS.json", "Exaltation for a tankbuster", $"mt{inv}, tank{inv}"),
            ("AST_ST_Heal.json", "Celestial Intersection for a tankbuster", $"mt !1889{inv}, tank !1889{inv}"),
            ("AST_ST_Heal.json", "Exaltation for a tankbuster", $"mt !2717{inv}, tank !2717{inv}"),
            ("AST_ST_Heal.json", "The Bole for a tankbuster", $"mouseover !3890{inv}, mt !3890{inv}, tank !3890{inv}"),
            ("DMU_Mit_AST.json", "Celestial Intersection on Hyperdrive's tank (boss target unknown)", $"ot !1889{inv}, tank !1889{inv}"),
        };
        var off = want.Where(w => Tg(w.File, w.Rule) != w.Target).Select(w => $"{w.File} {w.Rule}: {Tg(w.File, w.Rule)}").ToList();
        E2E("healer files: the main and off tank from BossMod's party roles, the old pick as the fallback", off.Count == 0, string.Join(" | ", off));
        // Every use of mt / ot keeps a fallback behind it, so a party BossMod has no roles for plays as before; and the rules
        // that follow HP (a hurt tank, a tank in danger, the Crust line) or the cast's own target never ask for a role.
        var healerFiles = Directory.GetFiles(examples, "*.json").Where(f => Path.GetFileName(f) is var n && (n.StartsWith("AST_") || n.StartsWith("WHM_") || n.StartsWith("SGE_") || n is "DMU_Mit_AST.json" or "DMU_Mit_WHM.json" or "DMU_Mit_SGE.json")).ToList();
        var targetRx = new System.Text.RegularExpressions.Regex("\"name\": \"([^\"]+)\"[^}]*?\"target\": \"([^\"]+)\"");
        var bare = new List<string>(); var hpRole = new List<string>(); var uses = 0;
        foreach (var f in healerFiles)
            foreach (System.Text.RegularExpressions.Match m in targetRx.Matches(File.ReadAllText(f)))
            {
                var parts = m.Groups[2].Value.Split(',').Select(x => x.Trim().Split(' ')[0].ToLowerInvariant()).ToList();
                if (!parts.Any(x => x is "mt" or "ot")) continue;
                uses++;
                if (parts[^1] is "mt" or "ot" || !parts.Any(x => x is "tank" or "heal")) bare.Add($"{Path.GetFileName(f)} {m.Groups[1].Value}");
                if (m.Groups[1].Value.Contains("in danger") || m.Groups[1].Value.Contains("hurt tank") || m.Groups[1].Value.Contains("Crust")) hpRole.Add($"{Path.GetFileName(f)} {m.Groups[1].Value}");
            }
        E2E("healer files: every mt / ot target has the lowest tank behind it", uses == want.Length + 2 && bare.Count == 0, $"{uses} uses; {string.Join(" | ", bare)}");
        E2E("healer files: rules that follow a tank's HP don't ask for a role", hpRole.Count == 0, string.Join(" | ", hpRole));
    }
    // 2026-12-18 (user: "Do the same for assylum and liturgy of the bell for WHM"): Asylum and the Bell where you stand (0, the
    // default: what the files did), on your target (1, `enemy`) or midway to it (2, `midway`); each variant is the base rule's
    // condition behind its option value, sits right before the base rule, and falls back to you with no enemy targeted.
    foreach (var (whmFile, opt, baseRule, onTarget, midway) in new[]
             {
                 ("WHM_AoE_Heal.json", "optAsylumAt", "Asylum (where you stand)", "Asylum (on your target)", "Asylum (midway to your target)"),
                 ("WHM_AoE_Heal.json", "optBellAt", "Liturgy of the Bell (where you stand)", "Liturgy of the Bell (on your target)", "Liturgy of the Bell (midway to your target)"),
                 ("WHM_ST_DPS.json", "optAsylumAt", "Asylum (on cooldown)", "Asylum (on cooldown, on your target)", "Asylum (on cooldown, midway to your target)"),
                 ("DMU_Mit_WHM.json", "optAsylumAt", "Asylum (plan, option)", "Asylum (plan, on your target)", "Asylum (plan, midway to your target)"),
                 ("DMU_Mit_WHM.json", "optBellAt", "Liturgy of the Bell (plan)", "Liturgy of the Bell (plan, on your target)", "Liturgy of the Bell (plan, midway to your target)"),
             })
    {
        var rs = AstRules(whmFile);
        int Ix(string n) => rs.FindIndex(r => Prop<string>(r, "Name") == n);
        E2E($"{whmFile}: {baseRule} where you stand, on your target or midway ({opt}, 0 by default)",
            AstDefines(whmFile)[opt] == "0" && Target(rs, baseRule) == "self" && Target(rs, onTarget) == "enemy, self" && Target(rs, midway) == "midway, self"
            && When(rs, onTarget) == $"{opt} == 1 && {When(rs, baseRule)}" && When(rs, midway) == $"{opt} == 2 && {When(rs, baseRule)}"
            && Ix(onTarget) == Ix(baseRule) - 2 && Ix(midway) == Ix(baseRule) - 1
            && Prop<uint>(AR(rs, onTarget), "ActionId") == Prop<uint>(AR(rs, baseRule), "ActionId") && Prop<bool>(AR(rs, onTarget), "Weave") == Prop<bool>(AR(rs, baseRule), "Weave")
            && Prop<bool>(AR(rs, midway), "Weave") == Prop<bool>(AR(rs, baseRule), "Weave"), When(rs, midway));
    }
    E2E("DMU_Mit_AST: The Bole also on Hyperdrive #1", Prop<string>(AR(AstRules("DMU_Mit_AST.json"), "The Bole (Hyperdrive, Wings, Thunder III, Maddening Orchestra)"), "WhenSource").Contains("(hyperdrive || wingsVeil"));
    E2E("DMU_Mit_WHM / DMU_Mit_AST: Ultimate Embrace's tank mitigation not before 0.6 s into the cast",
        new[] { "DMU_Mit_WHM.json", "DMU_Mit_AST.json" }.All(f => AstDefines(f)["ueBusters"] == "enemyCast(UltimateEmbrace) && enemyCastIn(UltimateEmbrace) > 0.2 && sinceCast(UltimateEmbrace) >= 0.6"));
    E2E("AST_AoE_DPS.json: trash Macrocosmos waits for Divination unless it is over 15 s off or held",
        Prop<string>(AR(AstRules("AST_AoE_DPS.json"), "Macrocosmos (a pack)"), "WhenSource").EndsWith("&& (divUp || cd(Divination) > 15 || holdDiv)"));
    // 2026-11-27 (user: "AST arcana are going out too early in the opener"): the opener's Play I card waits 2 s after Divination
    // (a GCD later, not its own weave window), as the 24 Astrologians of the user's Dancing Mad logs played it (median 2.0 s).
    foreach (var f in new[] { "AST_ST_DPS.json", "AST_AoE_DPS.json" })
    {
        var d = AstDefines(f);
        var play = Prop<string>(AR(AstRules(f), "Play I (The Balance or The Spear) in Divination"), "WhenSource");
        E2E($"{f}: the opener's Play I card 2 s after Divination (optOpenerCardDelay, cardWait), only in the first 30 s",
            d["optOpenerCardDelay"] == "2" && d["cardWait"] == "optOpenerCardDelay > 0 && combatTime < 30 && justUsed(Divination, optOpenerCardDelay)"
            && play.EndsWith("&& (divUp || !learned(Divination)) && !cardWait && (!retain || drawSoon)"), play);
    }
    foreach (var f in new[] { "AST_ST_DPS.json", "AST_AoE_DPS.json", "AST_ST_Heal.json", "AST_AoE_Heal.json" })
    {
        var text = File.ReadAllText(Path.Combine(examples, f));
        E2E($"{f}: no level gate, no level-100-only spell named", !System.Text.RegularExpressions.Regex.IsMatch(text, @"""when"":\s*""level >=") && !text.Contains("\"action\": \"Combust3\"") && !text.Contains("\"action\": \"Gravity2\"") && !text.Contains("\"action\": \"HeliosConjuction\""));
    }
}

foreach (var path in args.Skip(3))
{
    var loaded = Load(File.ReadAllText(path), path);
    var errs = Errors(loaded);
    E2E($"{Path.GetFileName(path)} compiles", errs.Count == 0, string.Join(" | ", errs));
    if (loaded.GetType().GetProperty("Set")!.GetValue(loaded) is { } set2)
    {
        var rules2 = ((IEnumerable)set2.GetType().GetProperty("Rules")!.GetValue(set2)!).Cast<object>().ToList();
        var targets = rules2.Where(r => r.GetType().GetProperty("TargetSource")!.GetValue(r) is not null).ToList();
        var isLayer = (bool)set2.GetType().GetProperty("Layer")!.GetValue(set2)!;
        E2E($"{Path.GetFileName(path)}: {rules2.Count} rules, {targets.Count} targeted, replaces {string.Join(",", (IEnumerable<string>)set2.GetType().GetProperty("ReplacesNames")!.GetValue(set2)!)}{(isLayer ? ", layer" : "")}", rules2.Count > 0);
        if (Path.GetFileName(path).StartsWith("DMU_") || Path.GetFileName(path).StartsWith("Mit_") || Path.GetFileName(path).StartsWith("DUN_"))
            E2E($"{Path.GetFileName(path)} is a layer", isLayer);
    }
}
E2E("SGE examples embedded", new[] { "SGE_ST_DPS", "SGE_AoE_DPS", "SGE_ST_Heal", "SGE_AoE_Heal" }.All(n => wrath.GetManifestResourceNames().Contains($"WrathCombo.CustomRules.Examples.{n}.json")));

// Every embedded example compiles with its own defaults.
foreach (var exRes in wrath.GetManifestResourceNames().Where(n => n.StartsWith("WrathCombo.CustomRules.Examples.") && n.EndsWith(".json")))
{
    using var stream = wrath.GetManifestResourceStream(exRes)!;
    var text = new StreamReader(stream).ReadToEnd();
    var exLoaded = Load(text, exRes);
    var errs = Errors(exLoaded);
    E2E($"embedded {exRes[32..]} compiles", errs.Count == 0, string.Join(" | ", errs));
    // Every option has a label and a tooltip written for it (not the name split into words, not an empty tooltip).
    var exOpts = ((System.Collections.IEnumerable?)exLoaded.GetType().GetProperty("Options")!.GetValue(exLoaded))?.Cast<object>().ToList() ?? [];
    var unexplained = exOpts.Select(o => (Name: (string)o.GetType().GetProperty("Name")!.GetValue(o)!, Help: (string)o.GetType().GetProperty("Help")!.GetValue(o)!))
        .Where(o => o.Help.Length == 0 || !System.Text.RegularExpressions.Regex.IsMatch(text, @"""options""[\s\S]*""" + o.Name + @""":\s*\{[^}]*""label""")).Select(o => o.Name).ToList();
    E2E($"embedded {exRes[32..]} options labelled and explained", unexplained.Count == 0, string.Join(", ", unexplained));
}
Console.WriteLine($"E2E: {(e2eFail == 0 ? "all passed" : $"{e2eFail} failed")}");
return fail + e2eFail == 0 ? 0 : 1;

#endregion

internal sealed class FakeSymbols(
    Dictionary<string, uint> actions,
    Dictionary<string, uint> statuses,
    Dictionary<string, Func<double>> gauge) : IRuleSymbols
{
    public bool TryResolveAction(string name, out uint id) => actions.TryGetValue(name, out id);
    public bool TryResolveStatus(string name, out uint id) => statuses.TryGetValue(name, out id);
    public bool TryResolveGauge(string field, out Func<double>? getter) => gauge.TryGetValue(field, out getter);
}

internal sealed class FakeRuntime : IRuleRuntime
{
    public HashSet<uint> Ready = [];
    public Dictionary<uint, uint> Hooks { get; } = [];
    public List<(uint Action, uint Trigger, RuleTarget Target)> Retargets = [];
    public bool Weave;
    public int WeaveCalls;
    public bool CanWeave() { WeaveCalls++; return Weave; }
    public bool ActionReady(uint actionId) => Ready.Contains(actionId);
    public uint OriginalHook(uint actionId) => Hooks.TryGetValue(actionId, out var h) ? h : actionId;
    public HashSet<RuleTarget> NoTargetFor = [];
    public uint Retarget(uint action, uint trigger, RuleTargetSpec[] targets) { Retargets.Add((action, trigger, targets[0].Kind)); return NoTargetFor.Contains(targets[0].Kind) ? 0 : action; }
}
