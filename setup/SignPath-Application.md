# Glass Browser — SignPath Foundation application draft

Status — prepared locally. The source repository is private/local and the form has not been submitted.

Official application: https://signpath.org/apply

## Form entries

| Field | Draft |
|---|---|
| Project Name | Glass Browser for Windows |
| Repository URL | Pending. Add the public GitHub or GitLab source repository URL after the owner approves publication. |
| Homepage URL | https://glass-browser.host67.com/ |
| Download URL | https://glass-browser.host67.com/ |
| Privacy Policy URL | A dedicated public privacy-policy URL is pending. The existing website includes the privacy section and a policy dialog. |
| Wikipedia URL | Leave empty. |
| Tagline | A customizable Windows browser focused on tab organization, reading, and privacy-conscious synchronization. |
| Category | Web browser / Internet, or the nearest available category. |
| Maintainer Type | Independent developer, subject to owner confirmation. |
| Build System | Windows PowerShell and .NET Framework C# compiler. Hosted automated builds are pending. |
| First Name, Last Name, Email | Project owner to provide in the application form. |
| Company Name | Leave empty unless applicable. |
| Primary Discovery Channel | AI assistant / ChatGPT, if available; otherwise Other. |
| Exact source | ChatGPT research of free code-signing programs for Windows desktop software. |

### Description

Glass is a Windows web browser with a customizable glass-themed interface. It helps users organize and restore tabs, manage bookmarks, read and translate web pages, access AI web services, and synchronize browser data across devices with client-side encryption. A downloadable Windows release and an informational website are available.

### Reputation

Glass 1.0 is a recently released project. Its public release and documentation are available at https://glass-browser.host67.com/. Broader independent adoption or community references have not yet been established. We will provide verifiable repository links, release history, and adoption evidence as they become available.

### Release evidence

- Public release page: https://glass-browser.host67.com/
- Windows x64 installer: https://glass-browser.host67.com/Glass-1.0-Setup-x64.exe
- Release SHA-256: https://glass-browser.host67.com/SHA256.txt
- Windows application and installer build scripts: `windows/build.ps1`, `setup/build.ps1`, `setup/release.ps1`.
- Current public release is unsigned. The browser executable and installer will both require signing verification.

## Prerequisites before submission

SignPath Foundation requires a maintained, released project under an OSI-approved open-source license, identifiable source repository, trusted automated build process, and evidence of project reputation. The publisher certificate is issued to SignPath Foundation. See https://signpath.org/terms.

- Owner to approve the public source repository and choose a suitable license for the original Glass code. A project-wide license is currently absent; third-party notices are in `licenses/`.
- Review rights and compatibility for browser host code, Microsoft WebView2 components and bootstrapper, filter lists, icons, wallpapers, and other redistributed dependencies. Keep all required notices. Ask SignPath about Microsoft-signed redistributed System Libraries and nested installer handling.
- Review the source tree for secrets, test fixtures, personal profiles, local account data, keys, cached archives, and unrelated binaries before any public commit. Do not publish host credentials, SQLite files, or development artifacts.
- Set up a hosted Windows build workflow on the approved source repository, with commit and release provenance. Configure maintainer and signing approval roles and MFA.
- Publish a dedicated privacy policy describing browser functions, external services, account data, synchronization and feedback, with relevant user controls. Link it directly from the release page and installer before submitting.
- Prepare an accurate Code signing policy for publication after approval. Include the SignPath Foundation attribution, team roles, and privacy policy link in accordance with their terms. Avoid claiming that signing services have been granted before approval.
- Add genuine reputation evidence where available. Application approval is not guaranteed for a newly launched project.

## After approval

Obtain signing configuration from SignPath Foundation and integrate it with the approved automated build. Sign the browser before embedding it in the installer, then sign the installer. Validate both Authenticode signatures and timestamps and confirm that the embedded browser is unchanged. Generate a fresh SHA-256 manifest, test installation and publish the verified package to the Glass website.

Do not install an untrusted root certificate or represent a self-signed developer certificate as trusted by Windows. The direct installer workflow in `setup/release.ps1` also supports a separately obtained trusted publisher certificate; SignPath will require its own approved cloud-signing integration.
