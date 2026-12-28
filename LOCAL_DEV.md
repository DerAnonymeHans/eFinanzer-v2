# Local Development Guide

## Requirements
- dotnet 10 SDK
  - Windows Powershell: https://builds.dotnet.microsoft.com/dotnet/scripts/v1/dotnet-install.ps1
  - Bash: https://builds.dotnet.microsoft.com/dotnet/scripts/v1/dotnet-install.sh
  - On Linux: Be careful to also install the ASP.NET Core SDK (the Web development framework). Normally it is directly bundled in the SDK but not in all package managers
- Node 26
  - https://nodejs.org/en/download
- docker
  - https://docs.docker.com/desktop/
- a Database viewer (technically optional, but very much recommended)
  - eg. DBeaver https://dbeaver.io/download/?start


## Step for step

### Starting the docker compose

For external dependencies like keycloak, victorialogs or the databases, there exists a ``src/local_dev/docker-compose.yml`` which can be run with `docker compose up`. 

#### Potential Problems
- Docker is not running. When using Docker Desktop, start Docker Desktop and wait until it loaded -> this starts the docker daemon in the background. Else, start the docker daemon using the command line:
  - bash: ``sudo systemctl start docker``
  - mac: ``open -a Docker``
- Docker compose not found
  - Install docker compose separately
- Ports already in use (localhost:5432 is standard for the efinanzer DB, localhost:5532 for keycloak)
  - shutdown the other program that uses the port if possible
  - change the port here (search for every usage of that number and replace it)

### Running the frontend

Navigate into the ``src/eFinanzerApp/efinanzer-app`` folder. Run the `npm install` command to install all missing dependencies (this can take a while). Then run `npm run start` to start the frontend. Open `localhost:3000` in the browser. If you are redirected to the login (`localhost:5532)`, everything is working.

#### Potential Problems
- Node or npm too old
  - Update them
- Port 3000 (standard port of the frontend) is already in use
  - shutdown the other program using it if possible (this is the best option!)
  - change the port of the frontend to something else
    - in ``vite.config.ts`` in the server section, update the port
    - in ``src/eFinanzer/Web/appsettings.json`` update the port in `AllowedOrigins`
    - open the keycloak UI (by default localhost:5532)
      - In ``Clients``, open the `efinanzer-app` client and update the `Valid redirect URI` and `Web origins` fieldes
    - None of these changes should be commited, but they are still version tracked. So please try to use option 1
- You changed the keycloak port (no login page when opening the frontend)
  - Set the correct keycloak port in ``.env.development``

### Creating a user in keycloak

Open keycloak in the browser (by default localhost:5532) and login using the admin credentials set in the docker-compose.yml (by default ``admin`` and `admin`). Switch the realm in the top left from `master` to `efinanzer`. Click on the ``Users`` menu point on the left. Click `Add User`. Set `Username`, `First Name` and `Last Name` and then `Create`. In the User details, click `Credentials` and `Set password`. Set `temporary` to false. This user can then be used to login for the efinanzer application.

Using your newly created user you can login in the login screen when opening the frontend.

#### Potential Problems
- Login not working despite correct credentials?
  - You probably created the user in the wrong realm (`master` instead of `efinanzer`)


### Running the backend

- Navigate into the ``src/eFinanzer/Web`` folder
- Set credentials
  - Duplicate the ``appsettings.TEMPLATE.secrets.json`` file and name it to `appsettings.Development.secrets.json`
  - Set the correct database connection string. By default, the connection string in already set string is correct. If you changed the port, update it here.
  - Set the correct keycloak client secret. Open the keycloak admin UI (localhost:5532), navigate to the efinanzer realm and to the Clients view. Select the ``efinanzer-backend`` client and click on the `Credentials` tab. View the `Client Secret`. If it is just starts (`*********`) click `Regenerate`. Then copy the secret and paste it in to the secrets file.
  - Create your own key for signing receipts and paste it into `ReceiptSigning` -> `PrivateKey`. Everything except signing works without it. Run the command in a bash (on Windows in the Git Bash, PowerShell damages the piped binary data):
    ```bash
    openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-384 | openssl pkcs8 -topk8 -nocrypt -outform DER | openssl base64 -A
    ```
    - The backend logs a warning that the public key is not configured, which can be ignored locally
  - Optional, only needed to download signed receipts: create a certificate for sealing PDFs. Run this in a bash in a folder outside of the repository and paste the content of `seal.txt` into `PdfSeal` -> `Certificate`:
    ```bash
    cat > seal.cnf <<'EOF'
    [req]
    prompt = no
    distinguished_name = name
    x509_extensions = extensions
    [name]
    O = StuRa HTWK Leipzig
    CN = eFinanzer
    [extensions]
    basicConstraints = critical, CA:FALSE
    keyUsage = critical, digitalSignature, nonRepudiation
    subjectKeyIdentifier = hash
    EOF
    openssl req -x509 -newkey rsa:3072 -nodes -sha256 -days 7300 -config seal.cnf -keyout seal.key -out seal.crt
    openssl pkcs12 -export -inkey seal.key -in seal.crt -passout pass: | openssl base64 -A > seal.txt
    ```
- Run the backend
  - Run ``dotnet run``. If it logs something like `Listening on https://localhost:7128` everything is working
- Now open the frontend and login. Then open the developer tools. Click on your name in the menu on the bottom left (profile page). Check which errors occur. If Cors errors are logged in the console, see the Potential Problems page. If the backends responds with errors (eg. HTTP 500) everything is working for you.


#### Potential problems
- Cors problems
  - If you have changed the frontend port, validate that you have updated it in `src/eFinanzer/Web/appsettings.json` in the ``AllowedOrigins`` section.
  - If you are using firefox, use a chromium based browser instead.
- HTTPS problems
  - Check if a warning that the dotnet developer certificate is not trusted was logged when starting the application. If so, do the following steps
  - run ``dotnet dev-certs https --clean``, then `dotnet dev-certs https`, restart the application and check again
  - If it logs, the certificate is only partially applied, try to use the script from the following repo, if you are using Ubuntu, Arch or Fedora: ``https://github.com/BorisWilhelms/create-dotnet-devcert``
- running ``dotnet restore`` may help sometimes
- An error like ``Set the configuration flag System.Globalization.Invariant to true`` (linux only)
  - install the missing packages
    - arch: ``sudo pacman -S icu``
    - debian/ubuntu: ``sudo apt install libicu-dev``
- An error like ``set AllowMissingPrunePackageData to TRUE``
  - This will only occur if you have not used the download script from above but instead used another package manager.
  - Should no longer occur as AllowMissingPrunePackageData was set to true in ``Directory.Build.props``


### Production key for signing receipts

- Create the private key with the command above and store it as GitHub secret `EFINANZER_RECEIPT_SIGNING_KEY`. Keep a safe copy outside of GitHub, secrets can't be read again.
- Print its public key and add it to `ReceiptSigning` -> `PublicKeys` in `src/eFinanzer/Web/appsettings.json`:
  ```bash
  echo "<private key>" | openssl base64 -d -A | openssl pkey -inform DER -pubout -outform DER | openssl base64 -A
  ```
- When replacing the key, add the new public key and keep the old ones, otherwise the old signatures become invalid


### Production certificate for sealing PDFs

eFinanzer seals a PDF when it is downloaded (PAdES B-B), so later changes are noticed. The time in the seal is the time of the server. Without a certificate signed documents can't be downloaded and unsigned ones are not sealed.

1. Create the certificate with the commands above. It is valid for 20 years.
2. Store the content of `seal.txt` as GitHub secret `EFINANZER_PDF_SEAL_CERTIFICATE`.
3. Keep `seal.key` and `seal.crt` in a safe place outside of GitHub and delete the other copies.

- PDF viewers show the certificate as untrusted until `seal.crt` is trusted there. Publish its fingerprint: `openssl x509 -in seal.crt -noout -fingerprint -sha256`
- A certificate of a CA works too. It needs the usage `digitalSignature` and `nonRepudiation`, and whoever checks a PDF has to reach the CRL or OCSP address in it. The PKCS#12 file must have no password and contain the chain: `openssl pkcs12 -export -inkey seal.key -in seal.crt -certfile chain.pem -passout pass: | openssl base64 -A`

Replacing the certificate:
- Do it before it expires (`openssl x509 -in seal.crt -noout -enddate`), afterwards sealing fails. Better do it about 10 years earlier, as some programs no longer accept a seal once its certificate expired. First add the old certificate to `PdfSeal` -> `FormerCertificates` in `src/eFinanzer/Web/appsettings.json`, otherwise eFinanzer no longer recognises the PDFs sealed with it. Then change the GitHub secret:
  ```bash
  openssl x509 -in seal.crt -outform DER | openssl base64 -A
  ```
- Keep the old `seal.crt` published, it is needed to check older PDFs. The signatures of the users don't depend on this certificate.
- If the key was leaked, replace it at once, don't add it to `FormerCertificates` and announce the old fingerprint as no longer trusted. All PDFs sealed with it become doubtful, download them again to get a new seal.


### Signatures in receipt templates

`data.signatures` contains the active signatures of the rendered document and is empty if nobody signed it. The fields are described in `ReceiptDocumentSignatureDto.cs`. `signedAt` is in UTC. Example, which prints everything needed to verify a signature later:

```typst
#for s in data.signatures [
  #block(breakable: false)[
    #let (date, time) = s.signedAt.split("T")
    #let (year, month, day) = date.split("-")
    *#s.userName* (#s.userId), digital unterschrieben am #day.#month.#year um #time.slice(0, 8) Uhr (UTC)
    #set text(size: 6pt)
    #set par(justify: false)
    Signatur: #s.signature \
    Schlüssel: #s.keyId \
    Datenhash (v#s.hashVersion): #s.dataHash \
    Beleg-ID: #data.receiptId, Dokument: #data.documentType, Feld: #s.signatureType, Rollen: #s.userRoles.join(", "), Zeitpunkt: #s.signedAt
  ]
]
```

All documents are PDF/A-2b, so rendering fails if they contain characters no font has. The Docker image contains Source Sans 3 and color emojis, but no Chinese, Japanese, Korean or Arabic for example. Other fonts of templates have to be added in `src/eFinanzer/Web/Dockerfile`.


### Applying the initial migration to the database 

- Stay inside the ``src/eFinanzer/Web`` folder
- Make sure the backend is no longer running
- Run ``dotnet ef migrations script``
  - If it says you need to run ``dotnet tool restore``, run it
- Copy the created SQL (all of it)
- Open a database viewer, in the following DBeaver
  - Connect to the locally running database
    - click the button on the top left, ``Create Connection``
    - Select postgresql, and set host, port, database, username and password to the correct values
    - click Test Connection. If it fails, check your connection settings again. If it works, create the connection
  - Create a sql script (in top menu bar, a file like icon)
  - Paste the SQL script
  - On the left of the sql script there are a few buttons. Run the third button (Run SQL script). The first button only runs one statement at a time


#### Potential Problems
- an error like ``The exception 'Value cannot be null. (Parameter 'Host')' was thrown``
  - Run ``dotnet ef migrations script -- --environment Development`` instead
  - Check if you have a typo in the filename `appsettings.Development.secrets.json` (casing matters)

  
### Checking if everything works

- Make sure docker-compose, the svelte frontend and the dotnet backend are all running
- Open the frontend in the browser and open the dev console
- Play around to see if everything is working
  - eg Click on your profile and create a Rollenänderungsantrag. If that works, you are good to go!