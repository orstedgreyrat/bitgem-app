# Bitgem archive node

Run a full Bitgem node that keeps every block since block 0 (an archive node).

## Setup (Windows)

1. Get `bitgemd.exe` and `bitgem-cli.exe` — build the [`bitgem`](https://github.com/orstedgreyrat/bitgem) node repo, or use a release — and put them in `node\`.
2. `data\bitgem.conf` is already here (archive config: `keepyear=0` keeps every block).
3. `Start.bat` starts the node (minimized), `Status.bat` shows sync progress, `Stop.bat` stops it.

The node connects to `main.bitgem.org`, opens no public port, and stores the chain in `data\`.
