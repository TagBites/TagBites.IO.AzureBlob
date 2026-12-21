# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.1.0] - 2026-12-22

### Changed
- Requires `TagBites.IO` 2.1.0.
- The `FullName` of every link starts with `/` and the parent of a top-level link is the root directory, previously `GetDirectory("x").FullName` was `x` with no parent.
- A lookup of a name with an extension, e.g. `notes.txt` or `v1.2`, in a missing container throws `RequestFailedException`, previously the file or directory was reported as missing.

### Fixed
- A directory with a dot in its name, e.g. `v1.2`, exists and can be moved and deleted, previously it was reported as missing.
- A recursive listing returns a directory without a marker blob, previously it returned only the files in it.
- A listing returns both a file and a directory of the same name, previously it returned the file twice.
- A file without an extension can be written with a shared access signature that does not allow listing, previously the write threw `RequestFailedException`.

## [2.0.0] - 2026-08-23

### Added
- Azure Blob Storage support for `TagBites.IO`.

[2.1.0]: https://github.com/TagBites/TagBites.IO.AzureBlob/compare/2.0.0...2.1.0
[2.0.0]: https://github.com/TagBites/TagBites.IO.AzureBlob/releases/tag/2.0.0
