# Code signing policy

Glass is an open-source GPL-3.0 project maintained through https://github.com/GHD88/Glass.

The project has submitted an application for free code signing from SignPath.io with a certificate provided by the SignPath Foundation. Releases currently published are unsigned by a trusted Windows publisher. Signing is subject to acceptance by the foundation and verification of the build.

The repository owner is responsible for maintaining the source code, reviewing contributions and approving releases. Approved signing roles and attribution will be updated when the service is granted.

Glass publishes cryptographically authenticated update manifests using a dedicated release update key. This key is independent of an Authenticode certificate, and a signed manifest does not replace Windows publisher signing. The public verification key is embedded in the browser. The release key is kept in the maintainer's Windows cryptographic key store.

See the [privacy policy](PRIVACY.md) for information about the handling of browser and account data.
