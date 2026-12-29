# ActionTrackerUi

This project was generated using [Angular CLI](https://github.com/angular/angular-cli) version 20.3.17.

## Development server

To start a local development server, run:

```bash
npm start
```

Once the server is running, open your browser and navigate to `https://localhost:4200/`. The application will automatically reload whenever you modify any of the source files.

The development server serves **HTTPS only** (the Azure AD app registration's redirect addresses are `https://localhost:4200/…`). It uses the ASP.NET Core development certificate this machine already trusts — the one the API on `https://localhost:7135` uses. `npm start` first runs `scripts/dev-cert.mjs`, which exports that certificate to the git-ignored `.ssl` folder when it is missing or out of date; after that `ng serve` works as well. On a machine without a trusted development certificate, run `dotnet dev-certs https --trust` once. Never commit the `.ssl` folder (it holds a private key).

## Code scaffolding

Angular CLI includes powerful code scaffolding tools. To generate a new component, run:

```bash
ng generate component component-name
```

For a complete list of available schematics (such as `components`, `directives`, or `pipes`), run:

```bash
ng generate --help
```

## Building

To build the project run:

```bash
ng build
```

This will compile your project and store the build artifacts in the `dist/` directory. By default, the production build optimizes your application for performance and speed.

## Running unit tests

To execute unit tests with the [Karma](https://karma-runner.github.io) test runner, use the following command:

```bash
ng test
```

## Running end-to-end tests

For end-to-end (e2e) testing, run:

```bash
ng e2e
```

Angular CLI does not come with an end-to-end testing framework by default. You can choose one that suits your needs.

## Additional Resources

For more information on using the Angular CLI, including detailed command references, visit the [Angular CLI Overview and Command Reference](https://angular.dev/tools/cli) page.
