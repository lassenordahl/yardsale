# App Store release

What Lasse has to do, in order, and what is already done. `tools/dev release ios --check` says what is still missing at any
time. Listing text: `docs/store/listing.md`. Running on your own iPhone and what to look at there: `docs/ios.md`.

## Lasse's list

Apple's approval in step 1 can take days, so start it a week or so before you want to publish.

### 1. Developer account
Waits until Lasse is ready to publish (his decision, 2026-12-22). Until then a free Apple Account signs the game for his own
iPhone: it runs for 7 days per install, with no TestFlight and no upload.

- [ ] Turn on two-factor authentication for your Apple Account.
- [ ] Enroll at <https://developer.apple.com/programs/enroll/>: 99 USD a year. As an **individual**, your legal name shows as
      the seller. As an **organization**, you need a legal entity and a D-U-N-S number first.
- [ ] Once approved, accept the license agreement at <https://developer.apple.com/account>.
- [ ] Copy the 10-character Team ID (Membership details) into `~/.config/yardsale/apple-team-id`. Not into this repo: it is public.

### 2. This Mac
- [x] Update macOS (27.3.1 since 2026-12-22, 63 GB free).
- [x] Xcode 27.3, license accepted. The whole app builds with it, unsigned (2026-12-22, 134 MB, no errors). It warns that
      libc++ no longer supports iOS 15; raise the minimum version if that becomes an error.
- [ ] Xcode, Settings, Accounts: sign in with the enrolled Apple Account.

Xcode 26 is no way back: Apple lists it for macOS 26 at most. If Unity's project does not compile in Xcode 27, update Unity
to a later 6000.3 release instead.

### 3. Decide
- [ ] **The name.** "Yardsale: Backcountry Skiing" (Lasse's pick, 2026-12-24). A name must be unique in the store, and App Store Connect only
      tells you when you create the app.
- [ ] **The bundle id.** `com.lassenordahl.yardsale`. It can never change after the first upload.
- [ ] **The price.** Free needs nothing more. A paid app also needs the Paid Apps agreement, bank details and tax forms.

### 4. Publish the privacy policy
- [x] `docs/store/privacy.html` is live at `https://lassenordahl.com/yardsale/privacy` (in the website repo, `apps/web/static/yardsale/`). The game's menu, SETTINGS links there and Apple checks it.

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

## TestFlight, and updates without Lasse at the Mac

TestFlight needs step 1 (paid), the Team ID, and the app created in step 6 (the listing and screenshots can wait).

- [ ] App Store Connect, Users and Access, Integrations: request API access (Account Holder), then Team Keys, Generate API
      Key with the **Admin** role. Apple does not document whether a lesser role can sign from the command line.
- [ ] The key downloads once. Move `AuthKey_<key id>.p8` into `~/.config/yardsale/` and write the Issuer ID from the same
      page into `~/.config/yardsale/apple-issuer-id`. Never commit either or paste the key into a chat: it controls the account.
- [ ] TestFlight, Internal Testing, +: a group with **Enable automatic distribution**, with yourself in it.
- [ ] Install Apple's TestFlight app on the iPhone.

Then `tools/dev release ios --upload` archives, signs and uploads. The Mac must be on, awake and online. A build expires after 90 days.

## Already done

- iPhone only, upright, iOS 15 or later, version 1.0. The build number is the UTC time of the upload, so it always rises.
  iPad stays off until someone tries the layout there: support can be added later, but not taken away.
- App icon (`tools/assets/app_icon.py`), the name "Yardsale" under it, and a loading screen.
- Real brands removed: the skis were painted as Atomic, HEAD and Nordica models, and Red Bull's logo and the pose sources
  shipped as unused files. App Review guideline 5.2 forbids others' trademarks. The skis are now Yardsale's own.
- Unity's privacy manifest is in the export. Hardware statistics are off, and the only networking is shared tracks ([shared-tracks.md](shared-tracks.md)).
- The encryption question is answered in Info.plist.
- Privacy policy, listing text, review notes, questionnaire answers, screenshots.
- `tools/dev release ios`: preflight, export, archive, sign, upload.

## Rules this follows (read 2026-12-22)

- [SDK minimum](https://developer.apple.com/news/upcoming-requirements/): the iOS 26 SDK or later since April 28, 2026.
- [Xcode and macOS versions](https://developer.apple.com/xcode/system-requirements/)
- [Screenshot sizes](https://developer.apple.com/help/app-store-connect/reference/app-information/screenshot-specifications/)
- [EU trader status](https://developer.apple.com/help/app-store-connect/manage-compliance-information/manage-european-union-digital-services-act-trader-requirements/)
- [App Review guidelines](https://developer.apple.com/app-store/review/guidelines/): 2.1 (complete), 5.1.1 (privacy policy), 5.2 (trademarks)
