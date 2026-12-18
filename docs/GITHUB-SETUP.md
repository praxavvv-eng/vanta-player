# Get VANTA Player built by GitHub (no coding, no terminal)

GitHub will build the Windows app for you in the cloud. You only click buttons.
This guide uses the exact button names. (There are no screenshots, because GitHub changes its look often; the names below are what to look for.)

You need: a web browser (Chrome or Edge works best), your computer, and about 30 minutes the first time.

---

## Part 1 - Create a free GitHub account (skip if you have one)
1. Go to **github.com** and click **Sign up**.
2. Enter your email, a password and a username. Finish the puzzle and the email code.
3. Choose the **Free** plan if asked.

## Part 2 - Create a PRIVATE repository (a private folder online)
1. Sign in. At the top right, click the **+** icon, then **New repository**.
2. **Repository name:** type `vanta-player`.
3. Under visibility, choose **Private**.  <- this keeps your project hidden from everyone.
4. Leave "Add a README file", ".gitignore" and "license" **unchecked/None**.
5. Click the green **Create repository** button.

## Part 3 - Put the project into it
1. Find the file **`VANTA-Project.zip`** I gave you. Right-click it, choose **Extract All...**, then **Extract**.
   Open the extracted folder until you see these items directly inside: `.github`, `assets`, `docs`, `installer`, `scripts`, `src`, `tests`, `README.md`, ...
   (If you only see one folder called `VantaPlayer`, open it first.)
2. On your new repository page, click **uploading an existing file** (a blue link in the middle).
   If you don't see it, click **Add file**, then **Upload files**.
3. In File Explorer, press **Ctrl + A** inside that folder to select everything, then **drag all of it** onto the GitHub page where it says "Drag files here".
   Wait until the progress finishes and the list of files appears.
   * Do not upload the zip file itself - upload the extracted contents.
   * `.github` looks like a normal folder in Windows. It must be included.
4. **If GitHub says there are too many files** (the browser upload limit is about 100 files per upload): do it in two rounds.
   Round 1: drag only the folder `src`, click **Commit changes**.
   Round 2: click **Add file -> Upload files** again and drag everything else (`.github`, `assets`, `docs`, `installer`, `scripts`, `tests` and the loose files), then **Commit changes**.
5. Scroll down, keep **Commit directly to the main branch** selected, and click the green **Commit changes** button.
6. Check: on the repository's main page you should see the folders `.github`, `assets`, `docs`, `installer`, `scripts`, `src`, `tests`.
   Click `.github`, then `workflows`: you must see **build-windows.yml**. If not, upload that folder again.

> Prefer an app? Alternative: install **GitHub Desktop**, choose **File -> Add local repository** (pick the extracted folder, click "create a repository"), then **Publish repository** and tick **Keep this code private**. This has no file-count limit.

## Part 4 - Run the build
The build starts by itself when you commit (it is set to run after every update to the main branch). You can also start it manually:
1. Click the **Actions** tab at the top of your repository.
2. If GitHub shows a green "I understand my workflows, go ahead and enable them" button, click it.
3. On the left, click **Build VANTA Player (Windows)**.
4. Click the **Run workflow** drop-down on the right, then the green **Run workflow** button.
5. Click the new row that appears (a yellow dot means it is running). The first build takes roughly 10-25 minutes.

## Part 5 - Download your files
1. When the dot turns into a green check, click the run's name.
2. Scroll to the **Artifacts** section at the bottom of the page.
3. Click **VANTA-Setup**, **VANTA-Portable** and **VANTA-Project** to download them.
   Each download is a `.zip` wrapper from GitHub: open it and you will find `VANTA-Setup.exe`, `VANTA-Portable.zip` and `VANTA-Project.zip` inside.
4. Run `VANTA-Setup.exe`. Windows may show **"Windows protected your PC"** because the installer is not signed with a paid certificate.
   Click **More info**, then **Run anyway**. (It is your own app, built from your own code.)

## If the build fails (red X)
That is normal for a first build of a large project. Do this:
1. Click the failed run, then look at the top of the page under **Summary**.
2. You will see a section called **Build errors (copy these and send them back)**.
3. Select that text, copy it, and paste it to me. I will fix the cause and give you updated files.
4. To update: upload the changed files the same way (Add file -> Upload files). Existing files are replaced when you commit.

If the Summary is empty: click the failed run, click the job **Build, test and package (Windows x64)**, expand the step with the red X, and copy the last ~50 lines.

## Keeping it free
* Private repositories on the GitHub Free plan get a monthly allowance of Actions time and 500 MB of artifact storage (this is what GitHub's documentation said when this was written; check **Settings -> Billing and plans** for your current numbers).
* Windows builds use up the allowance about twice as fast as Linux builds. A build of this app should use a small part of the month's allowance, so you can do many builds - but don't click **Run workflow** repeatedly for no reason.
* Each build produces roughly 200-300 MB of downloads. **After you have downloaded your files, delete the run's artifacts** (on the run page, click the trash icon next to each artifact) so you stay under 500 MB. The workflow keeps files for 14 days.
* The workflow uses only the standard free `windows-latest` runner. It never uses paid larger runners.
* Documentation-only changes (files ending in `.md`, the `docs` folder) do not trigger a build.

## Updating the repository later
To replace files with new versions I give you: extract the new zip, open your repository, click **Add file -> Upload files**, drag the changed files/folders in (keep the folder structure), and **Commit changes**. Files with the same name are replaced. Don't delete anything unless I tell you to.

## The build now checks itself
* The PowerShell scripts are syntax-checked first (a typo is reported with a line number within seconds).
* **If any unit test fails, the build fails and no downloads are produced.** The run summary lists what failed.
* Before the downloads are offered, the build verifies that the installer, portable ZIP and source ZIP exist, are not empty, and contain the VLC engine files.
* After the first green build, download **nuget-lockfiles** from the run page and add those `packages.lock.json` files to the repository (same folders). From then on every build uses exactly those package versions.

## What this does NOT prove
A green build means the code compiled and the packages were created. It does **not** prove that videos play correctly, that subtitles, fullscreen or hardware decoding work, or that the touchpad hold gesture works on your laptop. Please use `docs/TESTING.md` to check these on your laptop and tell me what you see.
