# Benchmark kit for Linux

Kit to measure the conversion times of `oskhtmltopdf` and of wkhtmltopdf 0.12.6.1 on a Linux computer without the sources,
the .NET SDK or PowerShell: Debian 12 or 13 (or a derivative with apt), x64 or arm64, e.g. a Raspberry Pi with a 64-bit
system. It runs the same script as the repository, `build/Benchmark/Measure-Conversions.ps1`, with the same cases C1-C6.

The kit is created by `build/Benchmark/New-BenchmarkKit.ps1` from the artifacts of `build/Publish.ps1`:

```
./build/Benchmark/New-BenchmarkKit.ps1 -Runtime linux-arm64
```

## Content

| File                                     | Purpose                                                                                   |
| ---                                      | ---                                                                                       |
| `setup.sh`                               | Prepares the computer: system packages, wkhtmltopdf, PowerShell, oskhtmltopdf, browser    |
| `run-benchmark.sh`                       | Runs the measures; its arguments are passed to the PowerShell script                     |
| `Measure-Conversions.ps1`                | Copy of `build/Benchmark/Measure-Conversions.ps1`                                         |
| `oskhtmltopdf-<version>-<rid>.tar.gz`    | Single-file executable of `oskhtmltopdf` to measure                                       |

What `setup.sh` downloads (it needs access to the internet):

- wkhtmltopdf: the official package `wkhtmltox_0.12.6.1-3.bookworm_<arch>.deb` from github.com/wkhtmltopdf/packaging,
  installed in `/usr/local/bin` (Debian 13 has no package `wkhtmltopdf` any more); another package can be given with the
  environment variable `WKHTMLTOX_URL`;
- PowerShell 7.7.0: the official archive `powershell-7.7.0-linux-<arch>.tar.gz`, extracted in `tools/pwsh` inside the kit,
  without installing it in the system (another version, 7.4 or later: `PWSH_VERSION=7.x.y bash setup.sh`);
- the build of `chrome-headless-shell` pinned by `oskhtmltopdf`, with `install-browser`.

## Usage

1. Copy the folder to the computer, e.g.:

   ```
   scp -r linux-arm64 user@computer:~/benchmark
   ```

2. Prepare the computer as a normal user (sudo asks for the password for apt). The script can be repeated: the steps already
   done are skipped, the archive of `oskhtmltopdf` is always extracted again.

   ```
   cd ~/benchmark
   bash setup.sh
   ```

3. Run the measures as the same user, **never as root** nor with `sudo`: Chrome does not start with the sandbox enabled and
   every conversion of `oskhtmltopdf` would fail with exit code 3 (both scripts refuse to run as root). On a small computer
   all the cases with 5 measured runs take a while: run them in a session that survives the end of the SSH connection
   (`tmux`, `screen` or `nohup`), with no other heavy program running.

   ```
   bash run-benchmark.sh                     # all the cases, 5 measured runs after a warm-up run
   bash run-benchmark.sh -Runs 3             # fewer runs
   bash run-benchmark.sh -Cases C1,C5        # only some cases
   nohup bash run-benchmark.sh > benchmark.log 2>&1 &
   ```

   The exit code is the number of failed runs (0 = all succeeded).

4. Copy the results back: every run creates `results/<yyyyMMdd-HHmmss>/` with `results.md` (system, versions, table of the
   medians), `results.csv` (all the runs) and the PDFs of the last run of each case and program.

   ```
   scp -r user@computer:~/benchmark/results .
   ```

## Another version

Create the kit again with `New-BenchmarkKit.ps1` in the same folder: the files of the kit and the archive are replaced, while
`results`, `tools` and `downloads` are kept. Then copy it to the computer and run `bash setup.sh` again: the archive with the
highest version is used and `install-browser` installs the build of the browser pinned by that version.

## Notes on the measures

- **Memory**: on Linux the script reads from `/proc` the program and all its descendants (the names of the browser processes
  are not reliable on Linux) and reports two peaks:
  - _Peak memory_: sum of the resident sets, sampled every 25 ms; it counts the memory shared by the browser processes more
    than once, so it can be larger than the RAM of the computer;
  - _Net peak memory_: sum of the proportional set sizes (PSS, from `/proc/<pid>/smaps_rollup`: each shared page divided
    among the processes that use it), sampled every 100 ms; the closest value to the memory actually used.

  With 1 GB of RAM the case C4 (20 objects loaded four at a time) can use the swap, and its times vary more.
- **PowerShell** itself uses about 100 MB during the measures, which are not available to the measured programs.
- **Variation**: a variation above 10% (marked with `(!)` in `results.md`) means disturbed measures, e.g. by the swap or by
  the reduction of the frequency of the processor (on a Raspberry Pi: `vcgencmd measure_temp` and `vcgencmd get_throttled`).
  The first measured run can still be slower than the others, after the warm-up run.
