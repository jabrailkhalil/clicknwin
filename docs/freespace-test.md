# FreeSpace scan time

We measured two FreeSpace builds on the same Windows PC with two local NTFS NVMe volumes. The earlier build walked the directory tree. The preview read the NTFS master file table (MFT) with administrator rights. It can count entries in directories where the earlier build received access errors. The workloads are similar but the total counts differ.

Each measurement starts at scanner entry and ends when the tree, sizes and hard link accounting are ready. It excludes drawing the UI and building the live search index. The scans ran below normal priority while other programs were open. The OS cache was left intact. We excluded one warm-up per mode and drive and alternated which build ran first within each pair.

| Pair | First build | C directory walk (s) | C MFT (s) | D directory walk (s) | D MFT (s) |
|---:|---|---:|---:|---:|---:|
| 1 | Directory walk | 4.751 | 9.706 | 2.771 | 4.020 |
| 2 | MFT | 9.213 | 3.860 | 6.322 | 1.583 |
| 3 | Directory walk | 4.861 | 6.147 | 3.067 | 4.495 |
| 4 | MFT | 7.753 | 3.564 | 6.567 | 1.469 |
| 5 | Directory walk | 7.896 | 13.108 | 2.794 | 4.065 |
| 6 | MFT | 7.599 | 3.005 | 6.355 | 1.505 |
| 7 | Directory walk | 4.812 | 6.034 | 2.768 | 4.079 |
| 8 | MFT | 8.208 | 3.057 | 5.883 | 1.588 |
| Median | | 7.676 | 4.947 | 4.475 | 2.804 |

| Drive | Median wall time reduction | Median CPU time, walk → MFT | Median peak process memory, walk → MFT |
|---|---:|---:|---:|
| C | 35.6% | 33.844 → 1.961 s | 538.0 → 697.0 MiB |
| D | 37.3% | 18.914 → 1.750 s | 476.0 → 619.5 MiB |

CPU time is summed across threads. The MFT build used more peak memory. Some individual MFT scans took longer. The results describe these volumes and builds only.
