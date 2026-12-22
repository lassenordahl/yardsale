# App Store release

What Lasse has to do, in order, and what is already done. `tools/dev release ios --check` says what is still missing at any
time. Listing text: `docs/store/listing.md`. Running on your own iPhone and what to look at there: `docs/ios.md`.

## Lasse's list

Steps 1 and 2 can run side by side. Apple's approval in step 1 can take days, so start it first.

### 1. Developer account
- [ ] Turn on two-factor authentication for your Apple Account.
- [ ] Enroll at <https://developer.apple.com/programs/enroll/>: 99 USD a year. As an **individual**, your legal name shows as
      the seller. As an **organization**, you need a legal entity and a D-U-N-S number first.
- [ ] Once approved, accept the license agreement at <https://developer.apple.com/account>.
- [ ] Copy the 10-character Team ID (Membership details) into `~/.config/yardsale/apple-team-id`. Not into this repo: it is public.

### 2. This Mac
- [ ] Free about 60 GB of disk (35 GB were free on 2026-12-22) for macOS, Xcode and the iOS platform.
- [ ] Update macOS from 15.2 to Tahoe 26.6 or later. Xcode 27 does not install on less.
- [ ] Update Xcode from the App Store (15.4 is installed; Apple takes builds from Xcode 26 or later only). Open it once,
      accept the license and install the iOS platform.
- [ ] Xcode, Settings, Accounts: sign in with the enrolled Apple Account.

If Unity's project does not compile in Xcode 27, install Xcode 26.6 from <https://developer.apple.com/download/all/>.
Apple still accepts it.

### 3. Decide
- [ ] **The name.** "Yardsale: Backcountry Ski" is the proposal. A name must be unique in the store, and App Store Connect only
      tells you when you create the app.
- [ ] **The bundle id.** `com.lassenordahl.yardsale`. It can never change after the first upload.
- [ ] **The price.** Free needs nothing more. A paid app also needs the Paid Apps agreement, bank details and tax forms.

### 4. Publish the privacy policy
- [ ] Put `docs/store/privacy.html` at `https://lassenordahl.com/yardsale/privacy`. The game's MENU links there and Apple checks it.

### 5. Play it on your iPhone
- [ ] Follow `docs/ios.md`. Nothing has run on a real iPhone yet, so frame rate, memory, heat and the thumb controls are
      unknown. Do not submit before this.

### 6. App Store Connect (<https://appstoreconnect.apple.com>)
- [ ] Apps, +, New App: iOS, the name, English (U.S.), the bundle id, SKU `yardsale-ios`. If the bundle id is not offered,
      register it first at <https://developer.apple.com/account/resources/identifiers/list>.
- [ ] Paste the text from `docs/store/listing.md`; upload `docs/store/screenshots/`.
- [ ] App Privacy, Age Rating and Category: the answers are in `docs/store/listing.md`.
- [ ] Declare your EU trader status (Digital Services Act). Everyone must answer. A trader's address, phone and email are
      shown in the EU store. Whether you are one is your call.
- [ ] Set the price and the countries. Add your phone and email under App Review contact.

### 7. Ship
- [ ] `tools/dev release ios --check` prints "Ready to archive."
- [ ] `tools/dev release ios --upload`
- [ ] Install the build from TestFlight and play it once more.
- [ ] Pick the build on the version page, **Add for Review**, **Submit**.

## Already done

- iPhone only, landscape, iOS 15 or later, version 1.0. The build number is the UTC time of the upload, so it always rises.
  iPad stays off until someone tries the layout there: support can be added later, but not taken away.
- App icon (`tools/assets/app_icon.py`), the name "Yardsale" under it, and a loading screen.
- Real brands removed: the skis were painted as Atomic, HEAD and Nordica models, and Red Bull's logo and the pose sources
  shipped as unused files. App Review guideline 5.2 forbids others' trademarks. The skis are now Yardsale's own.
- Unity's privacy manifest is in the export. Hardware statistics are off, and the game has no networking.
- The encryption question is answered in Info.plist.
- Privacy policy, listing text, review notes, questionnaire answers, screenshots.
- `tools/dev release ios`: preflight, export, archive, sign, upload.

## Rules this follows (read 2026-12-22)

- [SDK minimum](https://developer.apple.com/news/upcoming-requirements/): the iOS 26 SDK or later since April 28, 2026.
- [Xcode and macOS versions](https://developer.apple.com/xcode/system-requirements/)
- [Screenshot sizes](https://developer.apple.com/help/app-store-connect/reference/app-information/screenshot-specifications/)
- [EU trader status](https://developer.apple.com/help/app-store-connect/manage-compliance-information/manage-european-union-digital-services-act-trader-requirements/)
- [App Review guidelines](https://developer.apple.com/app-store/review/guidelines/): 2.1 (complete), 5.1.1 (privacy policy), 5.2 (trademarks)
