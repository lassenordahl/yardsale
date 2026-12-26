// The ride's taps: UIKit's own generators, so the phone's haptics setting is respected. Each is made ready again as it
// is used, so the next comes without a wait. Kinds are Ski.Sim.Play.Tap: tick, soft, rigid, heavy.
#import <UIKit/UIKit.h>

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
