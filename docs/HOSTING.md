# Putting the full version online

There is already an online copy at [kai-khedun.github.io/redline](https://kai-khedun.github.io/redline/), and it needs no server ([how](ONLINE.md)). This page is for running the full version, with live phones, on a server of your own.

How to get it onto the internet with a link you can send to anyone. It takes about 30 minutes the first time, most of it signing up. After that, one command updates it.

**What it costs:** nothing on Oracle's free tier, or $12 a month on DigitalOcean if Oracle has no room.

**What visitors can do:** open it, sign in as any role with one click, drag the week around, replay the match, and look at their own run. Nothing they enter is saved. The server refuses every change, not only the buttons.

## 1. Get a server

### Oracle Cloud (free)

Oracle's Always Free tier includes a small ARM server with no end date. Johannesburg is one of its regions, so it's close to home.

1. Sign up at [oracle.com/cloud/free](https://www.oracle.com/cloud/free/). Choose **South Africa Central (Johannesburg)** as the home region: free servers only exist in the home region, and it can't be changed later. It may ask for a card to check who you are.
2. Open **Compute → Instances → Create instance** and set:
   - **Image:** Canonical Ubuntu 24.04
   - **Shape:** Ampere, VM.Standard.A1.Flex, with **1 OCPU and 2 GB** of memory
   - **SSH keys:** Generate a key pair, then **download the private key**
   - **Public IP address:** yes
3. Open the server's subnet, then its security list, and add two **ingress rules**: source `0.0.0.0/0`, protocol TCP, destination ports `80` and `443`.
4. Note the server's **public IP address**.

Two things to know:

- **"Out of host capacity"** means Johannesburg has no free servers left at that moment. Try again later, or upgrade the account to Pay As You Go: the free server stays free, and you skip the queue. Set a budget alert if you do.
- **Oracle takes back free servers that sit idle** for a week: processor, network and memory all under 20%. Redline, Docker and Ubuntu together should stay above that on 2 GB, which is why the steps say 2 GB and not more.

### DigitalOcean ($12 a month)

Create a Droplet with Ubuntu 24.04, 2 GB of memory, and your SSH key. Ports 80 and 443 are already open. The user is `root` instead of `ubuntu`.

## 2. Give it a name

A name is needed for https, and phones only share their location with an https page.

- **Free:** sign in at [duckdns.org](https://www.duckdns.org), pick a name such as `redline-demo`, and set its IP to the server's. You get `redline-demo.duckdns.org`.
- **Your own:** buy a domain anywhere and add an **A record** pointing at the server's IP. This looks best on a CV.

## 3. Put Redline on it

Keep the key somewhere only you can read. Windows' ssh refuses a key other accounts can open:

```powershell
New-Item -ItemType Directory -Force "$HOME\.ssh"; Move-Item "$HOME\Downloads\ssh-key-*.key" "$HOME\.ssh\redline.key"
```

```powershell
icacls "$HOME\.ssh\redline.key" /inheritance:r /grant:r "${env:USERNAME}:R"
```

Then, with Docker Desktop running, from the project folder:

```powershell
.\scripts\deploy.ps1 -Server ubuntu@YOUR-IP -Site YOUR-NAME.duckdns.org -KeyFile "$HOME\.ssh\redline.key"
```

It builds the app on your computer for the server's kind of processor, copies it over, installs Docker there, makes the server's own passwords, creates the fictional season, and checks the page answers. At the end it prints the link.

Run the same command again to update it: the season and the server's passwords stay. Each time it copies about 140 MB, so how long it takes depends mostly on your upload speed. Add `-Fresh` when the season's generator has changed.

## If something is wrong

| What you see | What to do |
|---|---|
| "doesn't answer from here yet" | Check the name points at the server (`nslookup YOUR-NAME`), then the two ingress rules in step 1. It starts answering by itself. |
| "Permission denied (publickey)" | The key doesn't match the server, or the user is wrong: `ubuntu` on Oracle, `root` on DigitalOcean. |
| "UNPROTECTED PRIVATE KEY FILE" | Run the `icacls` line in step 3. |
| It worked, now it doesn't | See the log: `ssh -i "$HOME\.ssh\redline.key" ubuntu@YOUR-IP "cd redline && sudo docker compose -f docker-compose.public.yml logs --tail 50"` |

## What keeps it safe

- **Nothing is saved.** Every request that would change something is refused by the API, with a test that walks through every address it has.
- **Only the web page is reachable.** The database and the API have no ports open to the internet.
- **Passwords are made on the server** the first time and never leave it. None are in this repository.
- **Limits per visitor** on requests, uploads and live sessions, so one person can't use it all up.
- **Certificates** are fetched and renewed by the web server ([Caddy](https://caddyserver.com)) on its own.

## Taking it down

```powershell
ssh -i "$HOME\.ssh\redline.key" ubuntu@YOUR-IP "cd redline && sudo docker compose -f docker-compose.public.yml down -v"
```

Then terminate the instance in Oracle's console.
