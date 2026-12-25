// The ride's taps: UIKit's own generators, so the phone's haptics setting is respected. Each is made ready again as it
// is used, so the next comes without a wait. Kinds are Ski.Sim.Play.Tap: tick, soft, rigid, heavy.
// And its hum, one long buzz whose strength and grain follow the ride: Core Haptics, which has such a thing.
#import <UIKit/UIKit.h>
#import <CoreHaptics/CoreHaptics.h>

extern "C" void _SkiHaptic(int kind, float strength)
{
    static UISelectionFeedbackGenerator *tick;
    static UIImpactFeedbackGenerator *impacts[3];
    if (!tick)
    {
        tick = [[UISelectionFeedbackGenerator alloc] init];
        impacts[0] = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleSoft];
        impacts[1] = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleRigid];
        impacts[2] = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
    }
    if (kind == 0)
    {
        [tick selectionChanged];
        [tick prepare];
        return;
    }
    UIImpactFeedbackGenerator *impact = impacts[kind - 1];
    [impact impactOccurredWithIntensity:strength];
    [impact prepare];
}

static CHHapticEngine *engine;
static id<CHHapticAdvancedPatternPlayer> hum;
static bool humming;
static CFTimeInterval triedAt;

// The engine stops by itself when the game is put away; it is started again when next there is something to feel.
static bool Ready()
{
    if (hum) return true;
    if (!CHHapticEngine.capabilitiesForHardware.supportsHaptics) return false;
    // A phone that says no is not asked again every frame.
    if (triedAt > 0 && CACurrentMediaTime() - triedAt < 2) return false;
    triedAt = CACurrentMediaTime();
    NSError *error = nil;
    if (!engine)
    {
        engine = [[CHHapticEngine alloc] initAndReturnError:&error];
        if (!engine) return false;
        engine.playsHapticsOnly = YES;
        void (^gone)(void) = ^{ dispatch_async(dispatch_get_main_queue(), ^{ hum = nil; humming = false; }); };
        engine.stoppedHandler = ^(CHHapticEngineStoppedReason reason) { gone(); };
        engine.resetHandler = ^{ gone(); };
    }
    if (![engine startAndReturnError:&error]) return false;
    CHHapticEvent *buzz = [[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticContinuous
        parameters:@[[[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:1],
                     [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticSharpness value:0]]
        relativeTime:0 duration:20];
    CHHapticPattern *pattern = [[CHHapticPattern alloc] initWithEvents:@[buzz] parameters:@[] error:&error];
    if (!pattern) return false;
    hum = [engine createAdvancedPlayerWithPattern:pattern error:&error];
    hum.loopEnabled = YES;
    return hum != nil;
}

// strength 0 stops it; grain 0 is a deep, round push and 1 a fine, crisp buzz.
extern "C" void _SkiHum(float strength, float grain)
{
    NSError *error = nil;
    if (strength <= 0)
    {
        if (hum && humming) [hum stopAtTime:CHHapticTimeImmediate error:&error];
        humming = false;
        return;
    }
    if (!Ready()) return;
    NSArray *now = @[[[CHHapticDynamicParameter alloc] initWithParameterID:CHHapticDynamicParameterIDHapticIntensityControl value:strength relativeTime:0],
                     [[CHHapticDynamicParameter alloc] initWithParameterID:CHHapticDynamicParameterIDHapticSharpnessControl value:grain relativeTime:0]];
    if (!humming)
    {
        if (![hum startAtTime:CHHapticTimeImmediate error:&error]) { hum = nil; return; }
        humming = true;
    }
    [hum sendParameters:now atTime:CHHapticTimeImmediate error:&error];
}
