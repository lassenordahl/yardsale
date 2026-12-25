// The taps a jump gives the hand: UIKit's own generators, so the phone's haptics setting is respected.
#import <UIKit/UIKit.h>

static UISelectionFeedbackGenerator *tick;
static UIImpactFeedbackGenerator *rigid, *heavy;

extern "C" {
void _SkiHapticsReady(void)
{
    if (!tick)
    {
        tick = [[UISelectionFeedbackGenerator alloc] init];
        rigid = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleRigid];
        heavy = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
    }
    [tick prepare];
    [rigid prepare];
    [heavy prepare];
}
void _SkiHapticTick(void) { [tick selectionChanged]; [tick prepare]; }
void _SkiHapticRigid(float strength) { [rigid impactOccurredWithIntensity:strength]; }
void _SkiHapticHeavy(float strength) { [heavy impactOccurredWithIntensity:strength]; }
}
