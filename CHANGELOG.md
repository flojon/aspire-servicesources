# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this
project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html). While the
version is below `1.0.0`, a breaking change can ship in a minor release, so each one gets a
**Breaking** entry saying what breaks and how to migrate. A change that keeps compiling but
behaves differently is called out under **Changed** — read those before upgrading too, since
nothing will fail to build to warn you.

**Fixed** entries cover only bugs in already-*released* behavior. A bug introduced and fixed
within the same `[Unreleased]` cycle never shipped, so there is nothing for a consumer to have
hit and nothing to read about — the feature ships correct the first time, as if the bug had
never existed. Check the tag of the last release before adding one.

## [Unreleased]

### Breaking

- **The package no longer targets `net8.0` or `net9.0`; it targets `net10.0` only.** Both reach
  end of support on 10 November 2026. An AppHost on net8.0 or net9.0 fails to restore this
  version with a target-framework incompatibility. Move the AppHost to .NET 10, or stay on 0.8.x,
  which keeps all three targets.

### Added

- **`ServiceSources:CheckoutsDirectory` places managed checkouts outside the AppHost directory**
  ([#475]). Set it to an absolute local directory such as `C:\ss`, through the configuration key, the
  environment variable `ServiceSources__CheckoutsDirectory`, or `"checkoutsDirectory"` in
  `servicesources.local.json`. Checkouts then live at `<directory>\<hash>\checkouts\<name>`, where the hash
  of the AppHost path keeps AppHosts that share the directory apart, and a shorter root gives a deep
  AppHost room under the Windows path limit (not yet measured on a real deep AppHost). The default stays
  `<AppHost>\.servicesources\checkouts`, nothing is moved, and the path-too-long errors now suggest the
  setting. See [Placing checkouts outside the AppHost
  directory](docs/sources/repository.md#placing-checkouts-outside-the-apphost-directory).

- **`builder.UseInteractiveServiceConfiguration()` lets the dashboard choose a source for a service
  nobody configured, instead of the AppHost throwing** ([#128]). The service resolves to a registered
  placeholder that starts nothing, has no endpoints and shows `Not configured`. Once the dashboard is
  up, a dialog offers each such service the sources its catalog entry can use and asks a follow-up
  for any that need more (a Kubernetes context, a directory, a URL). A **Configure** command on the
  placeholder raises the same dialog later. The answer is merged into `servicesources.local.json`
  and takes effect the next time the AppHost starts; a file containing comments is refused rather
  than rewritten, and closing the dialog changes nothing. It is opt-in, ignored when `CI`, `TF_BUILD`
  or `JENKINS_URL` is set, in publish mode, and when `SERVICESOURCES_INTERACTIVE` is `false` (the
  setting the source-pick prompt already honours; `true` forces it on after the opt-in), in which
  case an unconfigured service throws as before. `GetServiceEndpoint()` and the type-returning
  `Unwrap<T>()` throw on a placeholder. See [Choosing a source in the
  dashboard](docs/guides/interactive-configuration.md).

- **A container can now `WithReference` a `"url"`-sourced service** ([#72], [#499]). It used to be refused
  at startup, because a `"url"` service has no resource for DCP to route container networking
  through. The container now starts with the URL injected as a literal, `scheme://host[:port]`
  (a default port is omitted; there is no path, query or credentials), in both the
  `INVENTORY_HTTPS` and `services__inventory__https__0` variables, and in any
  `WithEnvironment` or `WithArgs` value built from the service's endpoint, including one set
  inside an opaque `WithEnvironment(context => ...)` or `WithArgs(context => ...)` callback. A
  connection string built from the service's endpoint (`AddConnectionString(...)` then
  `WithReference`) reaches the container with the URL rewritten the same way. A loopback URL means
  the container itself, because Aspire gives these containers no route to the host. A value the
  package cannot turn into a literal (a conditional expression over the service, an endpoint
  property such as `TlsEnabled`, or a format specifier on its endpoint) stops the AppHost at
  startup with an error naming the container, the variable or argument and the service. Finding
  it runs the `WithEnvironment`/`WithArgs` callbacks of each container that references the service
  once at startup, ahead of DCP, without resolving any value they return; they run again when DCP
  evaluates them. The rewrite and the startup check do not run under `aspire publish`, which
  leaves the container's references as written and refuses none of them.

### Changed

- **The `YamlDotNet` minimum is now 18.1.2.** Earlier versions have a high severity advisory
  ([GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h)). An AppHost that pins an older
  `YamlDotNet` directly fails to restore with a downgrade error; raise or remove the pin.

- **A deferred `dotnet` service whose endpoints come from `Kestrel:Endpoints` now gets the same post-clone
  endpoint warning as one using `applicationUrl`** ([#398]). Aspire reads both while composing, so a cold
  checkout carries neither; the warning now also reads `Kestrel:Endpoints:*:Url` from the landed
  `appsettings` files, using the AppHost's own environment as Aspire does, and quotes what it found. Warm checkouts are
  unchanged: Aspire turns Kestrel endpoints into endpoints itself.

- **Several `"path"` services that resolve to one directory now run an identical `prepare` step once, not once per
  service** ([#446]). Identical means the same directory, command and `mode`; a different command or mode
  still runs on its own. It applies to a redirected group's members and to services sharing one `path.path`,
  within one AppHost start. If you relied on each service running its own copy, give them different commands.

- **A managed clone on Windows whose AppHost directory is too deep for git to keep its git
  directory in place now keeps its git directory in a short one under `%LOCALAPPDATA%\ServiceSources\git`** ([#479]).
  git fails every command with `'$GIT_DIR' too big` once the checkout path passes 215 characters (a
  limit compiled into git, measured on git 2.52.0.windows.1 only; [#474] had modelled it as a
  pack-file path and refused AppHost directories past about 129 characters). Now AppHost
  directories up to 170 characters clone in place, and up to 190 characters clone with `git clone --separate-git-dir`, leaving
  the working tree where it was and a `.git` file pointing at the short git directory. Beyond that
  ceiling the clone is still refused, with a message about the working-tree path. A working checkout is never moved, so a shallower AppHost clones as before; a git
  directory nothing refers to any more is deleted by the next deep clone once it has gone 14 days
  unused; an existing deep in-place checkout
  gets a notice to delete it and re-run. See
  [Troubleshooting](docs/troubleshooting.md#long-paths-on-windows).

- **A health check on a `"kubernetes"` service now applies instead of being skipped** ([#399]).
  `WithHttpHealthCheck` and `WithHealthCheck` reach the port-forward's resource, so `WaitFor(service)`
  also waits for the author's check. `"url"`, `"disabled"` and unconfigured
  services still skip the call. Remove a `WithHttpHealthCheck` that was only there to be skipped.
- **The error for `source: repository` on a service whose catalog entry has no repository now offers
  a switch to `url`, `container` or `kubernetes` again, but only where that source would actually
  resolve the entry** ([#378]). Each source answers for itself, through the same validation its own
  resolution runs, so a `url:` block with a blank url, a `container:` with no `image:`, or a
  `kubernetes:` entry with no `kubernetes.context` is not offered. The `path` remedy and the list of
  configuration layers that can set `source` are unchanged.

- **A `"kubernetes"` tunnel that exits after it was up is restarted, with a backoff** ([#490]). Before,
  a pod restart, a rollout or a dropped connection ended the `kubectl port-forward` for good and
  everything referencing the service lost it for the rest of the run. Now the same resource is started
  again after 1s, 2s, 4s … (at most 30s between attempts), logging each attempt, and left stopped with
  an error line after 8 restarts in a row; a tunnel that then stays up for 30s resets the count, and
  starting the resource yourself after it gave up does too. Starting it while a restart is waiting
  cancels that restart once it is up. A tunnel that stays running but
  unhealthy for 60s is logged once, with kubectl's last line. A tunnel that never came up,
  one the developer stopped, and one that Aspire could not launch are not restarted. Consumers see
  the same local port again but any connection open through the old tunnel is gone, so they must
  reconnect. See [the `"kubernetes"` source](docs/sources/kubernetes.md#readiness-and-a-dead-tunnel).
- **A changed `prepare` command no longer runs unprompted under `SetCheckoutTiming(CheckoutTiming.Eager)`
  or for a kind that cannot defer** ([#433]). The confirmation added in 0.8.0 only covered services
  that resolve on the deferred path. A warm checkout whose catalog command changed now makes
  `AddService` throw for such a service, naming it and the command, before anything runs or the
  marker is written. Continue by removing the explicit Eager timing so the dashboard asks, or, for
  a kind that cannot defer, by deleting the marker file the message names (or the checkout
  directory), after which the next start is a first use. It fails on every start until then, CI
  included. A declined command is also remembered for the rest of the run, so services sharing
  a checkout ask once instead of once each. See
  [a changed command asks first](docs/sources/repository.md).

### Fixed

- **A `"kubernetes"` service no longer counts as ready before its port-forward works, and one that
  fails to open is reported as failed** ([#490]). The service was `Running` as soon as the `kubectl`
  process had started, so a consumer's `WaitFor` released it before kubectl had resolved the Service or
  opened the tunnel: against a Service name that does not exist, the consumer started and failed to
  connect while the tunnel's own resource finished with exit code 1. The service now carries a built-in
  health check that connects to the tunnel's local port, so `WaitFor` holds until the tunnel accepts
  connections. A port-forward that exits before that point is marked `FailedToStart` (with kubectl's last
  line in the AppHost log), so a `WaitFor` dependent is held in `Waiting` instead of starting against a
  dead endpoint (Aspire holds it; it does not fail it). The probe is a plain TCP connect, which kubectl logs as `Handling connection for <port>`
  in the service's console. See [the `"kubernetes"` source](docs/sources/kubernetes.md#readiness-and-a-dead-tunnel).

- **The startup-failure notice for a `"kubernetes"` service that never launched now says why it
  usually happens** ([#490]). When Aspire reports `FailedToStart` with no exit code, the AppHost log
  adds that `kubectl` could not be launched and to check that it is installed and on the `PATH`.

## [0.8.0] - 2026-10-23

### Breaking

- **Deferred checkout is now the default for a cold `"repository"` service; `UseDeferredCheckout()` is
  obsolete** ([#216]). A service whose managed clone does not exist yet used to block
  `AddService()` until the checkout landed; it now registers stopped and starts once the clone
  finishes, so the dashboard comes up immediately and one failed clone costs one service rather
  than the whole AppHost. This is the behaviour `UseDeferredCheckout()` used to opt into — nothing
  changes for a warm checkout, a `path` override, or `aspire publish`.

  `UseDeferredCheckout()` is now redundant — deferred is what it always asked for, and that is
  already the default — so it is `[Obsolete]`; delete the call. The new
  `builder.SetCheckoutTiming(CheckoutTiming.Eager)` is the opt-out for an AppHost that needs every
  service running by the time `Build()` returns, kept permanently rather than as a migration
  window, since the package cannot detect an AppHost relying on the old ordering. A deferred
  `dotnet` service should still declare its own endpoints — `Configure<IResourceWithEndpoints>` in
  C#, or `withServiceHttpsEndpoint()`/`withServiceHttpEndpoint()` in a guest language ([#208]) —
  since a deferred checkout has no launch profile for Aspire to read endpoints from while
  composing.

  **`java` and `javascript` are affected too**, not only `dotnet`: both built-in kinds already
  supported deferral, so a cold checkout of either now defers by default as well, with no endpoint
  caveat (`java.port` and `javascript`'s allocated `http` endpoint are already fully known from the
  catalog, not synthesised from a launch profile). One consequence worth calling out: a `prepare`
  step's post-clone validation — and any `ServiceSourcesConfigurationException` the kind would have
  thrown at composition on the eager path (a missing wrapper, a bad `workingDirectory`) — now
  surfaces later, as that service's own resource state, rather than failing the AppHost synchronously
  at `AddService()`.

- **The Aspire floor is now 13.6.5** (was 13.5.2). `Aspire.Hosting` and `Aspire.Hosting.JavaScript`
  are floored at 13.6.5, so an AppHost still on Aspire 13.5.x gets a mixed Aspire family at restore
  (`NU1605` against its own `Aspire.AppHost.Sdk` and `Aspire.Hosting.AppHost`). Move the AppHost's
  `Aspire.AppHost.Sdk`, and any `Aspire.Hosting.JavaScript` reference, to 13.6.5 or later. The
  generated-code sample now needs Aspire CLI 13.6.5 or later.

### Added

- **An AppHost run from a linked git worktree starts from the main worktree's state.** Its first run
  copies `servicesources.local.json` and the saved source picks from the main worktree's AppHost, and
  a cold `"repository"` checkout borrows objects from the main worktree's checkout of the same
  repository instead of downloading everything. Seeding happens once; afterwards the worktree's
  files and checkouts are independent. A copied `path` override that resolves differently from the
  worktree is reported at startup.

- **`kind: java` also runs on Aspire's official `Aspire.Hosting.Java` integration** (preview).
  Reference it instead of `CommunityToolkit.Aspire.Hosting.Java` and `java` services run
  through it, with no catalog or AppHost change. When both are referenced the Community Toolkit's
  is used, so a package that arrives transitively changes nothing. An official preview older than
  `13.6.5-preview.1.26559.7` is reported at build time (`SERVICESOURCES003`), or else when the
  first `java` service resolves. `Unwrap<T>` takes the installed integration's resource type: `Aspire.Hosting.Java.JavaAppResource` for the
  official package, `JavaAppExecutableResource` for the Community Toolkit's.

- **A `dotnet` service can select its launch profile** ([#415]). A new `dotnet:` block in the yaml
  catalog takes `launchProfileName` (run under that `launchSettings.json` profile) and
  `excludeLaunchProfile` (run with none), and `WithLaunchProfile(...)` /
  `ExcludeLaunchProfile()` (`withLaunchProfile` / `excludeLaunchProfile` from TypeScript) are
  the code-catalog equivalents. It works on the `repository` source (including a deferred first
  checkout) and the `path` source. Three configuration errors come with it: naming a profile
  while excluding launch profiles, naming a profile the project's `launchSettings.json` does
  not contain (or a project with no `launchSettings.json` at all), and a `dotnet:` block, or
  the code-catalog calls, on a service whose kind is not `dotnet`.

- **A `repositories.<name>` entry can use the `"path"` source to point a whole `repositoryRef` group
  at an existing checkout** ([#416]). `{ "source": "path", "path": { "path": "../eShop" } }` (or
  `ServiceSources__Repositories__<name>__Source` and `__Path__Path`) redirects every grouped member
  whose source is `repository` or `path`, so a monorepo AppHost keeps its grouping without repeating
  a `path.path` per service. A member's own `path.path` still wins, and so does a `path:` its catalog
  entry declares for a `path` member (the author's layout, not a developer override); members on
  `url`, `container` or `kubernetes` are left alone, a member that sets its own `repository.ref` is
  refused at `AddService` whatever the checkout timing (a group's ref is shared, so no member's own
  applies), a group `ref` is ignored while the group is on `path`, and the builds of the members are
  serialized like any other `"path"` services in one repository. A
  `repositories` entry naming no declared repository is now reported at startup, as is a
  `repositories.<name>.path.path` set without `source`, which would otherwise be silently unread.
  A `prepare` on a `repositories.<name>` entry is never run, so it is ignored with a startup warning
  ([#448]); set `path.prepare` on each member service instead. An entry with `source: path` and no
  `path.path` is refused when the configuration is read.

### Changed

- **Docs: build serialization needs `ServiceSources:RepositoryRoot` or `buildGroup` when there is no
  `.git`** ([#449]). Without either, a `repositories.<name>` group directory and a sibling with its own
  `path.path` inside it are separate build groups and can build concurrently. A test now pins the
  layout; no behavior changed.
- **A cold `"repository"` checkout is no longer cloned at `AddService()`; the dashboard asks which
  ones to clone and start** ([#271]). In run mode, once the AppHost starts, one dialog lists the
  services whose managed clone does not exist yet, all checked. Checked services are cloned and
  started as before; unchecked ones are not cloned (unless a service sharing the repository is
  picked) and show a `Skipped` state. The answer is
  remembered in `.servicesources/selection.json` (git-ignored), so the next run asks only about
  services it has no entry for; delete the file, or one service's entry, to be asked again. Nothing
  here fails to build, but a service that used to start unattended now waits for the answer.

  An unanswered dialog does not hang the AppHost: closing it, or no answer within 5 minutes, starts
  every service that was waiting on it, as before, and saves nothing. A run with no dashboard to ask
  through never prompts and starts every service that has no saved choice, and so does a run where
  any of the `CI`, `TF_BUILD` (Azure Pipelines) or `JENKINS_URL` (Jenkins) environment variables is
  set (set `SERVICESOURCES_INTERACTIVE=true` to be asked anyway, or `false` to never be asked). A saved choice made for a different repository than the service now
  points at is asked about again. A warm checkout, a `path`
  override, `aspire publish` and `SetCheckoutTiming(CheckoutTiming.Eager)` are unchanged and never
  prompt. A service that `WaitFor`s a skipped service keeps waiting; the dialog lists what waits on
  each one. To get the previous behaviour back, call `builder.SetCheckoutTiming(CheckoutTiming.Eager)`
  before the first `AddService()`.

  Until a deferred service is ready, `aspire resource <name> start`, `stop`, `restart` and `rebuild` are refused
  with a message saying why ([#473], [#480]); the dashboard disables Start while the clone or a dialog is pending, and keeps it
  enabled on a `Skipped` service to show that message. A Start or Rebuild refused while the service is still
  on its way leaves it as it was: it still starts by itself once ready, and anything that
  `WaitFor`s or `WaitForCompletion`s it keeps waiting instead of failing.

- **A changed `prepare` command is confirmed in the dashboard before it re-runs** ([#298]). When
  the catalog's `prepare` command for a warm managed checkout is not the one that last succeeded
  there, the dashboard now shows the command and asks before running it; a first use, a moved
  commit and `always` mode still run unprompted. Only an explicit "Run"
  runs the step: closing the dialog, no answer within 5 minutes or a dialog that cannot be shown
  declines, and the service shows `Skipped` (restart the AppHost to be asked again). That
  deliberately differs from the cold-checkout source pick, which starts on timeout, because this is
  a consent gate on changed catalog code. With no dashboard the step runs unprompted and the log says
  why. Cost: the one run that needs asking is deferred even though the checkout is warm, so it loses
  composition-time launch-profile fidelity; `SetCheckoutTiming(CheckoutTiming.Eager)`, `aspire
  publish` and kinds that cannot defer are unchanged.

  While the dialog is open, and after Skip, Start is refused rather than running the service
  without the step you were asked to approve ([#473]).

### Fixed

- **Start no longer runs a deferred service that is still checking out or preparing, and the dashboard
  no longer offers a Stop that fails with a raw DCP 404** ([#473], [#480]). A Start sent while the
  service showed `Checking out` or `Preparing` reported success and ran against a checkout that was
  not ready; it is now refused with a message saying so, and the dashboard hides Stop and disables
  Restart for those states, and for the other pre-start states, where Stop used to fail because nothing was
  running.

- **Checkout progress lines show paths as written** ([#481]). `Resolving checkout of … into …` and
  `Checkout ready at …` showed `C:\\Users\\…` for `C:\Users\…`, doubling every backslash in a Windows
  path; they now read as the path on disk.

- **Configuration errors show file paths as written** ([#486]). The "no source configured" error and the
  other messages that name a file or directory on this machine (a misspelled root key, a missing
  launch settings file, a `path` service that does not exist, a worktree path override, and the like)
  showed `C:\\Users\\…` for `C:\Users\…`, doubling every backslash in a Windows path; they now read as
  the path on disk. Values you typed into the configuration are still echoed escaped.

- **`asJava`/`asJavaScript` inside an `addServiceCatalog` callback no longer hang a TypeScript
  AppHost** ([#463]). The first call made inside the nested callback never returned, and after 60s
  both callbacks timed out with `Callback 'callback_2_…' timed out after 60s` and the AppHost
  failed. `AsJava()` and `AsJavaScript()` now run off the RPC thread, as `AddServiceCatalog()`
  already did. C# AppHosts were not affected.

- **A `"repository"` clone no longer fails on Windows for repositories with long paths, and its
  leftovers no longer linger** ([#462]). git is now run with `core.longpaths=true` on Windows, the
  staging directory is named `.incoming-<8 hex>` instead of embedding the service name and a
  32-character GUID, and a staging directory whose clone died is removed by the next clone in that
  `checkouts` folder instead of after 24 hours. A clone still running in another AppHost is never
  touched, and read-only files git leaves in `.git` no longer block the cleanup. See
  [Troubleshooting](docs/troubleshooting.md#long-paths-on-windows). A clone whose pack files —
  including the temporary ones git writes when it repacks to borrow objects or during a later
  fetch — would pass `MAX_PATH`, which `core.longpaths` cannot fix, is now refused up front with the
  length it needs and the fix, each clone keeps `core.longpaths=true` in its own config, and the sweep logs
  each leftover it removes ([#474]).
- **Two `"path"` services in one repository no longer race on a shared project's `bin/` and
  `obj/`** ([#397]). Aspire starts independent resources at once, so two services whose projects
  share a `ProjectReference` ran two builds over the same output directory and one failed
  intermittently with `MSB4018` or `CS2012`
  ([microsoft/aspire#15190](https://github.com/microsoft/aspire/issues/15190)). Their builds now run
  one at a time, before the processes start; the processes still run concurrently. The group is the
  git repository the service directory sits in, and a new optional `buildGroup` catalog field
  (`WithBuildGroup` in code) names one explicitly for projects shared across repositories.
  `buildGroup` is now a reserved key, so a yaml service cannot use a custom `kind` of that name. Managed
  checkouts are unchanged, and the gate does not apply when an IDE or `dotnet watch` builds the
  project.

- **A failed clone's git output is shown as git wrote it** ([#465](https://github.com/flojon/aspire-servicesources/issues/465)). The failure message and the resource log escaped backslashes and apostrophes, so a Windows path read as `D:\\Source\\…` and an apostrophe as `\u0027`; they now appear as written, with git's lines joined by ` | `.
- **The error for a `disabled` service's endpoint reads as a sentence and no longer assumes a yaml catalog** ([#465](https://github.com/flojon/aspire-servicesources/issues/465)). The advice now starts with a capital and says "catalog entry" rather than `servicesources.yaml` entry, which is wrong for a catalog defined in code, and names the code-catalog helpers (`WithRepository`, `WithSharedRepository`, `WithContainer`; `WithProject` for a missing `project`).

## [0.7.0] - 2026-09-28

### Breaking

- **The `"local"` source is renamed to `"repository"`.** Same behavior — clone the catalog's
  `repository:` url, reconcile onto `ref` — new name: `"local"` was the only source whose value
  didn't match its own catalog block (`url`↔`url:`, `container`↔`container:`,
  `kubernetes`↔`kubernetes:`, but `local`↔`repository:`), and it collided in spelling, though not
  in meaning, with `servicesources.local.json` — a different "local" (per-developer settings)
  entirely. `"local"` is retired, not aliased: a `source: "local"` entry, a `defaultSource: local`
  catalog field, or a `.WithDefaultSource("local")` call now throws
  `ServiceSourcesConfigurationException` naming the rename and the fix, rather than silently
  resolving as before or falling through to a generic "unrecognized source" message. Change
  `source: "local"` to `source: "repository"` in `servicesources.local.json` (or wherever it's
  set), and `defaultSource: local`/`.WithDefaultSource("local")` to `"repository"` in the catalog,
  to migrate. The developer's per-service override block nested under `source` is renamed to match
  — see **Deprecated** below; unlike the source value, the old block name keeps working as a
  deprecated alias rather than being retired.
- **`path` is now a reserved `kind` name in `servicesources.yaml`.** The new `path:` catalog field
  (see **Added**) makes `path` a well-known top-level property of a service entry, so a yaml service
  declaring `kind: path` — a custom kind registered under that name — is now refused with "kind
  'path' collides with a well-known property", the same rule `kind: repository` or `kind: url`
  already hit: its options block would otherwise be read as the new field. Register the kind under
  another name. A kind used only through `WithKind("path", …)` in code is unaffected.

### Added

- **New source: `"path"`.** Points a service at a directory that's already checked out beside the
  AppHost — the shape a genuine monorepo has, with no clone, no `ref`, and no reconciliation ever
  involved:

  ```yaml
  services:
    orders:
      path: services/orders
      project: src/Orders.Api/Orders.Api.csproj
  ```

  ```json
  { "services": { "orders": { "source": "path" } } }
  ```

  It's the existing `local.path` mechanism (see **Deprecated** below) promoted to a first-class
  source, so a service already checked out next to the AppHost no longer needs a `repository:` url
  it has nothing to clone from, and every developer no longer has to write the same personal
  `local.path` override for a path that's actually a fact about the shared catalog. `path:` combines
  freely with `repository:`/`url:`/`container:`/`kubernetes:` on one entry — see
  [Combining sources on one catalog entry](docs/sources/index.md#combining-sources-on-one-catalog-entry)
  — so one developer can clone the service while another uses the copy they already have. A
  catalog-declared `path:` is written relative to the AppHost directory and confined to the
  repository the AppHost lives in (the nearest directory holding `.git`), so `../Orders.Api` beside a
  `src/MyApp.AppHost/` works while an absolute path or one climbing out of the repository is refused;
  a developer's own override (`path.path` in `servicesources.local.json`) is unconfined, exactly like
  `repository.path` today. A copy with no `.git` — a source archive, or a container build context that
  leaves it out — names its root with the new `ServiceSources:RepositoryRoot` setting (e.g.
  `ServiceSources__RepositoryRoot=/src`, or `"repositoryRoot"` in `servicesources.local.json`),
  read only when no `.git` is found; with neither, the AppHost directory is the boundary. `prepare` runs as `once`/`always`/`never` — never `oncePerCommit`, since there's
  no separate commit for the directory to move to on its own, so an unwritten `mode`, or a catalog's
  `oncePerCommit` written for the `"repository"` source on the same entry, means `once` there. A
  catalog-declared `path:`'s own `prepare:` block runs normally; under a `path.path` override it is
  not run, exactly as under `repository.path`, and a startup notice shows the command to declare as your
  own `path.prepare`. See [the `"path"` source](docs/sources/path.md) for the
  full behavior, including `defaultSource: path` and its (lack of) interaction with
  `UseDeferredCheckout()` and `repositories:` grouping.
- **A `"disabled"` source for `AddService`.** Turns a service off — `AddService("orders")` still
  returns a valid resource builder, but nothing runs and nothing is reachable — without deleting
  the `AddService` call or the catalog entry. Needs no catalog block: set
  `"source": "disabled"` in `servicesources.local.json` for a service declared any other way.
  Configuration calls (`WithEnvironment`, `WithReference`, endpoints, commands, …) are skipped and
  logged exactly as they are for `"url"`/`"kubernetes"`, and a consumer's `WaitFor`/`WaitForCompletion`
  on a disabled service resolves immediately instead of waiting, the same protection `"url"` has
  against #170. See [the `"disabled"` source](docs/sources/disabled.md).

- **`Unwrap<T>` overload that takes a configuration delegate, and skips it instead of throwing
  when the service doesn't resolve to a `T`.** The existing `Unwrap<T>()` has to throw then, because
  it has to hand back a `T` builder and there is none to give; the new
  `Unwrap<T>(Action<IResourceBuilder<T>> configure)` returns the service itself instead, so
  `configure` is simply skipped and the skip is logged at startup, the same way `WithEnvironment`
  and every other native method already behave:

  ```csharp
  service
      .Unwrap<JavaScriptAppResource>(js => js.WithRunScript("dev"))
      .WithEnvironment("MODE", "dev");
  ```

  That covers the `"url"`, `"kubernetes"` and `"disabled"` sources, and a reachable source that
  resolves to a different resource type — a `java` service switched to `"container"` in
  `servicesources.local.json` — so a switch like that no longer breaks a `Program.cs` calling
  kind-specific vocabulary. `Unwrap<IResourceWithWaitSupport>(...)` on a `"kubernetes"` service
  still runs against the port-forward, matching `WaitFor`.

  A call **no** source the catalog entry declares could ever satisfy — `Unwrap<ProjectResource>`
  on a `kind: java` service with a `container:` block — throws at startup instead, naming each
  declared source and the type it resolves to, since no source switch would ever make it apply.

- **`ILocalResourceKind.ResourceType`**, an optional member naming the type every resource the
  kind's `Resolve` returns is, or derives from. The built-in `java` and `javascript` kinds declare
  theirs. It is what lets `Unwrap<T>(configure)` tell a call no source could satisfy apart from
  one a source switch skipped; a kind that doesn't declare it is assumed to match anything, so it
  never causes that throw. A kind that declares one is held to it: a resource from its `Resolve` or
  `ResolveDeferred` that is not that type fails startup, as does a `ResourceType` that returns null
  or throws, naming the service and kind.

### Deprecated

- **The developer's per-service block for the `"repository"` source is renamed from `local` to
  `repository`, matching the source's own name.** `"local"` was the same spelling collision one
  level down that motivated the source rename above — `"repository": { ... }` paired with a
  `"local": { ... }` block for its settings read oddly next to each other, and, unlike every other
  source, didn't match `servicesources.local.json`'s own use of "local" for something else. Unlike
  the source value, `local` is a deprecated alias here, not a retired spelling: it keeps resolving
  exactly as it does today (also as the environment-variable segment,
  `ServiceSources__Services__<service>__Local__Ref`), behind a one-time startup notice naming the
  new spelling. Setting both `local` and `repository` on the same entry is a configuration error —
  there is no rule for which one would win. Migrate by renaming the key: `"local": { "path": "...",
  "ref": "..." } }` becomes `"repository": { "path": "...", "ref": "..." } }`.
- **`repository.path` is deprecated in favor of the new `"path"` source.** The `"path"` source
  resolves a directory the same way — no clone, no ref — as a first-class source
  (`"source": "path"`, `"path": { "path": "..." }`) rather than a hidden mode of `"repository"`.
  `repository.path` keeps working exactly as it does today; there is no removal planned. A
  developer using it now gets a one-time startup notice naming the replacement:

  ```
  warn: Aspire.Hosting.ServiceSources
        Service 'orders': 'repository.path' is deprecated. Use the 'path' source instead:
        "source": "path", "path": { "path": "/home/dev/code/orders" } — which resolves the
        directory the same way, with no clone and no ref.
  ```

  A `repository.prepare` block doesn't carry over by itself — it isn't read under `"path"` — so
  when one is declared the notice also says to move it to `path.prepare`. The catalog's own
  `prepare` step is not run in the directory under either spelling. (The deprecated `local` alias
  above behaves the same way here too: a service still written under `local` gets both notices,
  independently.)

## [0.6.0] - 2026-09-24

### Breaking

- **A late `UseDeferredCheckout()` call now throws instead of silently no-opping** ([#345]).
  `UseDeferredCheckout()` must be called before the first `AddService(...)` — that is where the
  defer-or-not decision is made for each service, and it used to have no effect on any service
  resolved before the call, with nothing said about it. It now throws
  `ServiceSourcesConfigurationException` as soon as it detects a service already resolved on the
  builder, the same way a too-late `AddServiceCatalog(...)` call already does. Move
  `builder.UseDeferredCheckout()` above every `AddService(...)` call to migrate — it belongs near
  the top of the AppHost, next to `AddServiceCatalog()` and `AddLocalKind()`.

- **`AddService` returns `IResourceBuilder<ServiceResource>`** ([#313]). `ServiceResource` is a
  concrete, sealed class implementing `IResourceWithServiceDiscovery`, `IResourceWithEnvironment`,
  `IResourceWithArgs`, `IResourceWithEndpoints` and `IResourceWithWaitSupport` — so
  `WithEnvironment`, `WithReference`, `WithArgs`, `WithHttpEndpoint`/`WithHttpsEndpoint`, `WaitFor`
  and `WaitForCompletion` now bind directly on the result of `AddService(...)`, for every source
  (`local`, `container`, `kubernetes`, `url`). `Configure<T>` and the ten
  `WithService*`/`WaitForService*` guest-language shims are removed — there is nothing left for
  them to reach that native vocabulary doesn't already cover:

  ```csharp
  // before
  builder.AddService("orders")
      .Configure<IResourceWithEnvironment>(r => r.WithReference(ordersDb))
      .Configure<IResourceWithWaitSupport>(r => r.WaitForCompletion(migrations));

  // after
  builder.AddService("orders")
      .WithReference(ordersDb)
      .WaitForCompletion(migrations);
  ```

  `As<T>()` is **renamed** to `Unwrap<T>()`, not removed: `As*` is Aspire's own convention for
  reinterpreting a resource for publish while returning the *same* builder type (`AsHttp2Service`,
  and similar) — never a downcast to a different type, which is exactly what this method does, so
  it moves off that prefix. The capability is unchanged: it stays the escape hatch for
  kind-specific vocabulary the five interfaces don't cover, on a non-`dotnet` `local` kind's own
  resource type — `service.Unwrap<JavaScriptAppResource>().WithRunScript("dev")` keeps working
  exactly as `service.As<JavaScriptAppResource>().WithRunScript("dev")` did. `GetServiceEndpoint()`
  and `GetEndpoint(...)` are unaffected either way.

  `ServiceResource` is never the object DCP registers or runs — it dual-writes configuration to
  the real, source-specific resource behind it (Aspire's own `ProjectResource` for `local`; an
  internal container/executable resource for `container`/`kubernetes`; nothing at all for `url`,
  which has no process to configure). An assembly compiled against an earlier version that names
  `IResourceWithServiceDiscovery` as `AddService`'s return type, or calls
  `Configure<T>`/`As<T>`/any `WithService*` method, no longer compiles against this version.

### Deprecated

- **`UseJava()`/`UseJavaScript()` are obsolete** ([#350]). Both were made unnecessary by #340 —
  `java`/`javascript` are built-in local kinds that `LocalKindRegistry` falls back to when nothing
  is registered — but kept existing without saying so. Neither ever let you substitute a different
  handler either: each hardcodes the same built-in `JavaLocalResourceKind`/`JavaScriptLocalKind`
  the fallback already constructs, so calling one changes nothing about how the kind resolves.
  Delete the call — and delete it rather than adding an `AddLocalKind` call alongside it, since
  `UseJava()`/`UseJavaScript()` still occupy the registration slot the same way any `AddLocalKind`
  call does, and a second registration for the same name throws. To register a *different*
  `ILocalResourceKind` for `"java"`/`"javascript"` (e.g. a test double), call
  `AddLocalKind("java"/"javascript", yourKind)` directly instead — that is the only method of the
  two that takes a handler.

### Added

- **Catalog entries can declare a `defaultSource`, so a service resolves without a
  `servicesources.local.json` entry at all** ([#158]). `defaultSource: local` in yaml, or
  `.WithDefaultSource("local")` in a code-declared catalog, projects that value as the
  lowest-precedence configuration layer — below `servicesources.local.json`, so any real layer
  still overrides it. Only the bare source name is projected, never a per-source field, so
  switching a defaulted service to a different source from a higher layer never leaves a stale
  field behind. **A catalog declaring `defaultSource: local` means every developer, and CI, clones
  that repository by default** — pin an explicit source in CI if that is not wanted. A
  default-derived entry is excluded from the parallel checkout prefetch (#76); its first clone, if
  the AppHost actually adds it, runs serialized rather than in parallel with the others.
- **`java`/`javascript` local services export OpenTelemetry to the dashboard.** `kind: dotnet`
  already gets this for free from Aspire's own `AddProject`; `AddJavaApp`/`AddNodeApp`/
  `AddViteApp` and friends do not, so the `java` and `javascript` kind handlers now call
  `WithOtlpExporter()` themselves — the same call any Aspire apphost adds by hand for an
  executable resource. `container`/`kubernetes`/`url` sources are unaffected: they point at a
  pre-built image or an already-running endpoint the AppHost has no process to inject into.
- **The service catalog can be authored in code** ([#134]). `builder.AddServiceCatalog(catalog => …)`
  declares services in the AppHost's own language — C# directly, TypeScript (and other guest
  languages) through Aspire's Type System — instead of, or alongside, `servicesources.yaml`. All
  four sources are covered: `WithRepository`/`WithKind` for `"local"`, `WithUrl` for `"url"`,
  `WithContainer` for `"container"`, `WithKubernetes` for `"kubernetes"`. A service declared in both
  catalogs is an error naming both sources — not a merge, and not a silent precedence rule. Yaml
  stays fully supported as one provider; `servicesources.local.json` is still required either way —
  see the README's "Authoring the catalog in code" section.
- **`WithPrepare` on the code-authored catalog** ([#134]). The code-authoring equivalent of yaml's
  `prepare:` block — a bootstrap command the `"local"` source runs inside the materialized checkout
  before the kind is allowed to judge it.
- **Typed `AsJava`/`AsJavaScript` handles** ([#134]). Sugar over `WithKind("java"/"javascript", …)`:
  each hands the caller a fluent options handle (`JavaKindOptionsBuilder`/
  `JavaScriptKindOptionsBuilder`) instead of a raw `Dictionary<string, object>`. The two shipped
  kinds' options classes (`JavaKindOptions`/`JavaScriptKindOptions`) stay `internal` — only the
  handles are public.
- **`java.scheme`, so a `kind: java` service can declare an HTTPS endpoint** ([#247]). Previously
  the endpoint was always named and served as `http`, so an AppHost whose Java service actually
  speaks TLS had to compensate with a second, redundant `WithHttpsEndpoint` from outside the kind.
  `scheme: https` (catalog-only, like `port`; defaults to `http`) names the endpoint `https`
  instead, matching `container.scheme`/`kubernetes.scheme`. Getting the app to actually serve TLS
  stays a framework concern reached from the AppHost — `As<JavaAppExecutableResource>()` paired
  with Aspire's `WithHttpsCertificateConfiguration` — rather than something the kind wires up
  itself.
- **`scheme` on `WithContainer`/`WithKubernetes` in the code-authored catalog** ([#134]). Names
  that source's endpoint scheme — the code-authoring surface for what was previously reachable
  only through yaml's `scheme` field.
- **Repositories as a first-class handle, and grouping several services onto one checkout**
  ([#291], fixes [#66]). `AddRepository`/`WithSharedRepository` in code, and `repositories:`/
  `repositoryRef:` in yaml, let several services share one repository: cloned once and reconciled
  onto one ref, at `.servicesources/checkouts/<repository name>/`, instead of once per service.
  **An existing catalog is unaffected until you opt a repository into grouping** — an ungrouped
  service's checkout path, and everything about how it resolves, is unchanged; two services that
  happen to name the same `repository:` URL without joining a `repositories:` entry still get one
  checkout each, and are now suggested (not required) to group. See the README's "Several services
  from one repository".
- **`prepare` moves to the repository for a grouped service** ([#291]). A shared repository's
  bootstrap command is declared once — on the `repositories:` entry, or the handle `AddRepository`
  returns — rather than on each member service, and runs once for the whole group's shared
  checkout rather than once per member.
- **`ServiceSources:Repositories:<name>` developer-config section** ([#291]). The per-repository
  counterpart of a service's own `local` block: override a grouped repository's `ref` for every
  member at once, in `servicesources.local.json` or any layer above it, instead of a member's own
  `local.ref` — which a grouped service can no longer set (its ref belongs to the whole group).
- **`LocalKinds`, `EndpointScheme`, `JavaScriptAppTypes` and `JavaScriptPackageManagers` are
  public** ([#314]). Previously `internal` constant holders whose values callers could only find
  in prose; now discoverable from the API, the way Aspire's own `KnownResourceStates` and
  `KnownResourceCommands` are. The methods that accept these values still take `string`.
- **Endpoint changes made after a `url` or `kubernetes` service resolves are now detected, reverted
  and reported** ([#372]). Aspire's own `withEndpointCallback`, `withHttpEndpointCallback` and
  `withHttpsEndpointCallback` are reachable from a guest-language AppHost — and the shape they take,
  `EndpointUpdateContext`, is `internal` to Aspire, so no C# shadow can project them. They mutated an
  out-of-band service's endpoint with no warning at all, which for a `kubernetes` service repointed
  the real `kubectl port-forward`, sending the configuration to a different process than the one the
  AppHost author meant. Each service's endpoints are now fingerprinted as its source registers them,
  and anything changed, added or removed between resolve and start is put back, in one warning naming
  the endpoint and the fields that changed — `Service 'orders': endpoint 'https' was changed after
  this service resolved (IsExternal) and has been put back. Its source is 'kubernetes' — …` — so the
  outcome matches what gating the equivalent C# call already does. An endpoint *added* this way is
  removed again, so a reference taken to it before start will not resolve, and the warning says so.
  This measures the state rather than the call, so it also caught `WithExternalHttpEndpoints`
  ([#359]), which sets `IsExternal` on existing endpoints directly from C# and was likewise
  unreported — an in-place writer no method-name audit had found. That call is now gated at the call
  site instead, and is the entry below; the detector stays the backstop for the guest-language
  callbacks and for whatever is found next. Nothing changes for a
  `local` or `container` service, where configuring an endpoint after resolution is legitimate and
  nothing is installed. The guest-language behaviour was measured in TypeScript, through
  `samples/DemoAppHostTypeScript`; other guest languages share the same capability ids but were not
  measured.

### Changed

- **`repositoryRef` is a reserved top-level key** ([#291]). Every `ServiceMetadata` property
  reserves its yaml name against a `kind`'s own name (`AddLocalKind`/`UseJavaScript`/`UseJava`
  refuse a kind whose name collides with one), and `RepositoryRef` is a new one — a kind literally
  named `repositoryRef` can no longer be registered. A silent public-behaviour change in the sense
  the top of this file describes, though vanishingly unlikely to affect anyone in practice.
- **Two ungrouped services declaring the same repository URL now warn at startup** ([#291]). Not
  an error — an existing catalog written this way keeps working — but ServiceSources now names
  them and suggests grouping via `repositoryRef`/`WithSharedRepository` instead of each paying for
  its own checkout of the same repository.

- **`LocalKindConfig.Parse<T>` accepts an already-typed instance** ([#134]). A `WithKind(kind,
  options)` call in code can pass an already-typed options object directly — `Parse<T>` now returns
  it unchanged instead of round-tripping it through yaml, and throws a clearer error naming both
  types if the options object doesn't match what the kind expects. A dictionary (the shape yaml
  itself produces) still round-trips exactly as before.

- **`java`/`javascript` are built-in local kinds, resolved the same way `dotnet` always has been**
  ([#314]). `AddService()` now resolves a `kind: java`/`kind: javascript` service whether or not
  `UseJava()`/`UseJavaScript()` was ever called — `LocalKindRegistry` falls back to the built-in
  handler when nothing was explicitly registered for the name. `UseJava()`/`UseJavaScript()` still
  exist and still work exactly as before, for the one case they remain useful: substituting a
  different `ILocalResourceKind` for the name. The "call this before the first `AddService()`"
  ordering contract no longer applies to either kind.

### Fixed

- **`WithExternalHttpEndpoints` on a `url` or `kubernetes` service is now skipped and reported
  instead of applied silently** ([#359]). Aspire's method does not add an annotation — it walks the
  ones the service already has and writes `IsExternal` on each `http`/`https` one — so it went
  straight past the check every other endpoint call in this package goes through, and neither warned
  nor appeared in the skipped-calls tally. For a `kubernetes` service that write landed on the real
  `kubectl port-forward`'s own endpoint, publishing a port-forward to the world on the strength of a
  line the AppHost author wrote about the service behind it. The call is now intercepted the same way
  `WithHttpEndpoint` and `WithHttpsEndpoint` already are: nothing is written, and the service's
  existing skip message names this call by name — `Service 'orders': skipped
  WithExternalHttpEndpoints because its source is 'kubernetes' — …` — rather than naming the three
  endpoint methods the shared label covers, which this one forwards to none of. A service that calls
  both surfaces still gets one grouped message. Nothing changes for a `local` or `container` service,
  where the call applies exactly as before. The detector added in this release ([#372]) reported this
  after the fact; with the call skipped there is no longer any change for it to find, so there is one
  warning rather than two, and the detector remains the backstop for the guest-language endpoint
  callbacks, which no C# shadow can reach.

- **A configured or caller-controlled name can no longer forge a line in a message this package
  writes** ([#372], [#375], [#385]). Every name these messages quote — a service, a backing service,
  a repository, a launch profile's URL, an endpoint — used to be interpolated exactly as configured
  or as reported by git/Kubernetes, so one carrying a newline, a Unicode line separator, a closing
  quote or an apostrophe could end the line early, or write a sentence of its own into output a
  reader trusts. Every site now composes through one seam that escapes each name by construction and
  caps all but the URLs and paths a cut would rob of the diagnosis they carry — a message naming ten
  services still names all ten: the refusals raised while a source resolves, the builders behind the
  startup-failure notice, the `configuration that nothing read` audits, the launch-profile endpoint
  warning, the failed prefetch notice, the out-of-band log messages (the skip warning on a `url`/
  `kubernetes` service, `Unwrap<T>`'s refusal, and the `url`-container refusal), the cause text
  `ServiceSourcesConfigurationException.Describe` flattens, and the Git/Java/JavaScript/Kubernetes
  exception hierarchies (`GitAuthenticationFailedException`, `KubernetesSecretException`,
  `PrepareLaunchException`) plus the structured-logging and `prepare`-command output sinks. `RS0030`,
  the analyzer banning a raw exception constructor, moves from a tolerated warning to a build error
  project-wide, so a future call site that skips the seam fails CI instead of shipping. Entirely
  internal: no public type or method this package documents changed, so there is nothing to migrate
  on your side.

- **The remedy every out-of-band message offers no longer dead-ends** ([#372]). Four messages
  offered the same way back under this AppHost's control, each in its own words and all of them as
  an unconditional instruction: the warning for configuration skipped on a `url` or `kubernetes`
  service, the `Unwrap<T>` exception for each of those two sources, and the exception refusing a
  container's reference to a `url` service. But a service whose `servicesources.yaml` entry declares
  neither a repository nor a `container` block, which is the ordinary shape of a service that is
  only ever a url, got `ServiceSourcesConfigurationException` on both options offered. All four now
  share one sentence, which names what the catalog entry has to carry for each option, so a reader
  either makes the switch or learns from the message why it is not theirs to make. The follow-on
  error for the `local` half now says where `project` belongs too — on the `servicesources.yaml`
  entry beside `repository`, not in `servicesources.local.json`, which only chooses the source.

- **An ungrouped service's repository url is now validated as required** ([#318]). A code-declared
  service (`WithRepository(url)`) or a yaml service with neither `repository:` nor `repositoryRef:`
  (and no `url:`/`container:`/`kubernetes:` block either) used to sail through with a blank
  repository url, which only surfaced later as a confusing failure once the git client tried to
  clone it. `WithRepository` now rejects an empty or whitespace url immediately, naming the
  service, the same way `ServiceCatalogBuilder.AddRepository` already does; the yaml loader now
  rejects the equivalent shape at catalog load, naming the service, the same way it already
  rejects an entirely empty service entry. A service that legitimately has no local checkout —
  one sourced only from `url:`/`container:`/`kubernetes:` — is unaffected.

- **`source: local` on a service that declares no repository is now refused instead of cloning an
  empty url** ([#362]). [#318]'s check runs at catalog load and deliberately exempts an entry
  declaring only `url:`/`container:`/`kubernetes:`, because those are legitimate shapes. But a
  developer's `source` is chosen independently of which blocks the entry populates, so picking
  `local` for one of them reached the git client with a blank repository url anyway — the exact
  symptom [#318] fixed, by another route. Every non-`dotnet` kind was exposed, and so was a
  `dotnet` service that declared `project:` alongside its `url:` block. The `local` source now
  fails with a `ServiceSourcesConfigurationException` naming the service, the catalog that declares
  no repository for it, and the configuration key that chose the source — before any clone or
  network work, so a cold checkout is never paid for to reach the verdict. It says how to give the
  service a repository, in the terms of the catalog that declared it — yaml properties for a yaml
  entry, builder calls for a code-declared one — and names the `source` key in the register this
  package uses wherever a value can come from any configuration layer, so a `source` set by the
  environment or by a catalog `defaultSource` does not send its reader to edit a file that holds
  nothing. It deliberately does **not** suggest switching the source to `url`, `container` or
  `kubernetes`: whether any of those would resolve depends on that source's own preconditions, which
  this check does not read, so an entry merely declaring the block is not enough to make the advice
  true. The speculative prefetch skips such a service too, so resolving a well-formed sibling no
  longer starts a background clone of a blank url for one the AppHost never added. A `local.path`
  override is unaffected: it points at a checkout that already exists, so nothing is cloned and the
  absent `repository` costs it nothing.

  "Declares no repository" now includes a `repository:` whose value is only whitespace, which every
  decision built on the repository url spells the same way. Two consequences a yaml catalog can see:
  a service whose `repository:` holds `"   "` is refused by the check above, where it previously
  reached the git client and failed as a clone of `'   '`; and two ungrouped `local` services
  sharing such a value no longer raise the "declare the same repository, but none of them are
  grouped" warning, since no checkout would ever be cloned for either of them.

- **The reserved-kind-name check is scoped to the service that actually names the kind from yaml**
  ([#133], [#317]). `url`, `container`, `kubernetes`, `repository`, `project`, `defaultRef` and
  `kind` collide with a well-known `ServiceMetadata` yaml property, so a kind by one of those names
  can't have its own options block in a service's yaml entry. That check now runs in
  `ServiceCatalogLoader.Load`, per service, rather than in `LocalKindRegistry.Register` for the
  whole AppHost — registering the handler (`AddLocalKind`) always succeeds regardless of the name; a
  service declared entirely in code (`WithKind(kind, options)`, [#134]) shares no yaml document with
  these properties and is unaffected either way. Only a service whose own `servicesources.yaml`
  entry actually names the reserved kind is rejected, naming the service and the kind.

## [0.5.1] - 2026-09-07

_There is no 0.5.0. That tag's release failed to publish to nuget.org and GitHub's immutable-release
protection then blocked reusing the name, so this version carries what would have been 0.5.0._

### Breaking

- **`ILocalResourceKind.Validate` takes the service's resolved checkout directory**
  ([#63]). The signature gains a `repoRoot` parameter in the position `Resolve` already has it:

  ```csharp
  public void Validate(string serviceName, object? rawConfig)                  // before
  public void Validate(string serviceName, string repoRoot, object? rawConfig)  // after
  ```

  **Nothing fails to build, so read this even though your AppHost still compiles.** `Validate` is
  a defaulted interface member: a kind still declaring the old two-parameter method compiles clean
  against the new interface, it simply stops implementing it, and core calls the do-nothing default
  in its place. Every rejection that method made would quietly stop running, and the typo'd options
  block it used to name would reach `Resolve` and surface as "the handler failed while creating its
  resource" instead. There is no compiler diagnostic for that, so `AddLocalKind` now refuses a
  handler that declares a `Validate` not matching the interface member, naming the kind and the
  method it found. Registering the kind is what tells you; the build will not.

  To migrate, add the parameter. A kind that only parsed its options block needs nothing else. A
  kind that never implemented `Validate` at all is unaffected — the default stands, and the check
  above says nothing about it, as it does not about a migrated kind that keeps an old-shaped method
  of its own. `Resolve`, `SupportsDeferredCheckout` and `ResolveDeferred` are untouched.

  **A second silent change, and this one has no registration-time refusal to catch it: `Validate`
  is no longer called for a service on the deferred path.** It is paired with `Resolve`, which core
  does not call there either — under
  [`UseDeferredCheckout()`](docs/sources/repository.md#first-run-deferred-checkout) there is no checkout for it to
  judge the service against, so `ResolveDeferred` is called instead. **If your kind can answer
  `true` from `SupportsDeferredCheckout` and validates its options block only in `Validate`, that
  block stops being validated at all for a deferred service.** Parse and reject it from
  `ResolveDeferred` too, and hand the working-tree checks back as
  `DeferredLocalResource.ValidateCheckout` as before. No trip wire is possible for this one:
  implementing both `Validate` and `ResolveDeferred` is the ordinary, correct arrangement — the
  built-in `java` kind is one — so anything detectable here would fire on working code. Saying it
  is the only warning there is. Both shipped kinds already validate in `ResolveDeferred` and are
  unaffected; a kind that leaves `SupportsDeferredCheckout` at its `false` default never reaches
  this path at all.

  What the parameter buys is the check a kind could not make before: `repoRoot` is the same
  directory `Resolve` is about to get, already cloned and checked out, so a `workingDirectory`,
  an entry-point file or a lockfile that the repository doesn't actually have can be reported from
  `Validate` — where nothing of the service is in the app model yet — instead of from halfway
  through building the resource. That is what the built-in `dotnet` kind has always done with its
  `project` file, and core's "report it from `ILocalResourceKind.Validate` instead" message is now
  advice a handler author can act on.

  Handing it a checkout that has to be there is also what drops `Validate` off the deferred path
  above, and it moves the call: core runs `Validate` after resolving the checkout rather than
  before. That changes when a bad options block is reported, for **every** `"local"` service and
  not just the first — see the **Changed** entry below. The "the handler failed while creating its
  resource" wrapper on the deferred path now points at `DeferredLocalResource.ValidateCheckout`
  rather than at `Validate`, which core does not call there.

- **The `.JavaScript` and `.Java` satellite packages are gone. Their kinds ship in
  `KoalaSoft.Aspire.Hosting.ServiceSources`, and your AppHost references Aspire's hosting
  package for the language directly** ([#187]). To migrate, drop the satellite, reference core,
  and add the hosting package you actually use:

  ```bash
  dotnet remove package KoalaSoft.Aspire.Hosting.ServiceSources.JavaScript
  dotnet add package KoalaSoft.Aspire.Hosting.ServiceSources
  dotnet add package Aspire.Hosting.JavaScript
  ```

  | `kind` | Package to reference | Minimum |
  | --- | --- | --- |
  | `java` | `CommunityToolkit.Aspire.Hosting.Java` | 13.3.0 |
  | `javascript` | `Aspire.Hosting.JavaScript` | 13.5.2 |

  Nothing in `servicesources.yaml`, `servicesources.local.json`, the options blocks or the public
  API changes: `UseJavaScript()` and `UseJava()` keep their names, signatures and namespace, and a
  guest-language AppHost keeps `useJavaScript()`/`useJava()`. Only where they come from changes.

  Leaving a satellite reference in place does not keep working — it resolves a core that no longer
  has a satellite to pair with. There is nothing to keep in step any more, though: the `NU1107`
  lockstep between core and a satellite ([#79]) is gone with them, and the version of the hosting
  package is yours to pick at or above the minimum above.

  The dependency isolation the satellites existed for ([#89]) is unchanged, and is now enforced
  without a package: core compiles against both hosting packages but references them with
  `PrivateAssets="all"`, so they appear in no nuspec and an AppHost declaring no `javascript`
  service inherits neither that package nor the Aspire floor it carries. Assemblies resolve
  per-method at JIT time, so the assembly is needed only when a service of that kind actually
  resolves.

  Forget one and you are told which. A referenced version below the minimum fails the build,
  naming the package and the version that resolved — `SERVICESOURCES001` for
  `Aspire.Hosting.JavaScript`, `SERVICESOURCES002` for `CommunityToolkit.Aspire.Hosting.Java`. A
  prerelease of the minimum counts as below it, since a preview cut before that release carries
  its assembly version and would otherwise bind and then fail on a missing member. The check
  reaches a package reached transitively as well as a direct one. Missing entirely, the first
  `AddService()` for a service of that kind fails with a message naming the package to install —
  which is the only report a guest-language AppHost gets, since it consumes core through a project
  reference the Aspire CLI generates and that imports no build-time checks. Where the package
  arrived transitively and neither remedy is yours to apply, `ServiceSourcesSkipGuestLanguageFloorCheck=true`
  turns the build-time check off for that project and leaves the run-time report standing.

- **`SERVICESOURCES_GIT_TOKEN` is now scoped to one host, and requires
  `SERVICESOURCES_GIT_HOST` to be set at all** ([#223]). The environment-token credential helper
  used to answer every `git credential fill` request it was consulted for, regardless of which
  host git was asking about — a catalog listing services from more than one host would offer this
  token to all of them, not just the one it was meant for. It now reads the host git asks about
  and only answers when it matches `SERVICESOURCES_GIT_HOST` (host, and port if the URL has one —
  the same `host:port` shape `git credential` itself uses, case-insensitively).

  **This breaks a deployment that relies on `SERVICESOURCES_GIT_TOKEN` alone.** Without
  `SERVICESOURCES_GIT_HOST` the helper now answers nothing, where it previously answered
  everything — the safe default, not the compatible one. To migrate, set
  `SERVICESOURCES_GIT_HOST` to the host (and port) the token is for, e.g.
  `git.internal.example` or `git.internal.example:8443`. `SERVICESOURCES_GIT_USERNAME` is
  unaffected; nothing changes for a repository resolved through your own git credential helper
  (Git Credential Manager, `osxkeychain`, `libsecret`, ...) rather than this environment-variable
  rung.

### Added

- **A backing service can be reached in a dev cluster: `source: "kubernetes"`** ([#144]). The
  database, broker or cache a service connects to now has the third source the service side has had
  all along — a `kubectl port-forward` this AppHost opens and Aspire manages, with the connection
  string addressing its local end:

  ```jsonc
  {
    "backingServices": {
      "orders-db": {
        "source": "kubernetes",
        "kubernetes": {
          "service": "orders-pg-rw",
          "port": 5432,
          "context": "dev-west",
          "namespace": "orders",
          "connectionString": "Host=localhost;Port=${port};Database=orders;Username=dev;Password=hunter2"
        }
      }
    }
  }
  ```

  The AppHost's own code is unchanged — the same `AddBackingService("orders-db", local: …)` call,
  the same handle, and the same `ConnectionStrings__orders-db` the app reads. The `kubectl` process
  appears in the dashboard as `orders-db-tunnel`, beneath the backing service it serves, and carries
  kubectl's output.

  **`WaitFor` on a backing service means something again under this source.** The local end of the
  tunnel carries a TCP health check, and `WaitFor` waits for running *and* healthy — so a consumer
  holds back until something is actually listening. Without it the connection-string resource
  reports running as soon as its template resolves, which is immediately: measured against a tunnel
  that took 8 seconds to come up, the consumer started at 3.4s rather than 11.5s, about five seconds
  before anything was there to connect to. It is part of the source rather than an option, since a
  wait that silently does nothing is worse than no wait.

  **Write `${port}`, not a number**, and a connection string that names none is refused at startup —
  with one exception, added below in the same release: a template that is exactly one `${secret:…}`
  carries a port already.
  The local port is allocated so that two forwarded backing services cannot collide, so it is not a
  number anyone can write down — and the failure the refusal prevents is silent: `Port=5432` copied
  out of a manifest addresses that port on the developer's own machine, where their own database
  container may well be listening, and the AppHost would connect to the wrong database with every
  resource reporting healthy. The message names the shell as well as the spelling, because a
  template whose `${port}` was expanded away before the AppHost ran — `${…}` is a shell variable
  too, and double quotes do not protect it — arrives looking exactly like one that never had it.

  **Several ports go through one tunnel** ([#233]). `port` takes either a number or a block that
  names each port, and a connection string reaches a named one as `${port:<name>}`:

  ```jsonc
  "orders-events": {
    "source": "kubernetes",
    "kubernetes": {
      "service": "rabbitmq",
      "port": { "amqp": 5672, "management": 15672 },
      "context": "dev-west",
      "connectionString": "amqp://dev:hunter2@localhost:${port:amqp}/"
    }
  }
  ```

  One `kubectl` invocation carries every pair, because it can — measured against a two-port Service
  in `kind`, where one process forwarded both and carried real traffic on each. Two entries would
  mean two processes and two tunnels to the same Service. Each forwarded port gets its own health
  check, and all of them hang off the backing service, so a `WaitFor` waits for the whole tunnel
  rather than for whichever port happened to be registered.

  A single `port` is unchanged, and `${port}` remains its spelling. The two do not mix: `${port}`
  against a block that names its ports is refused naming the ports it forwards, and `${port:<name>}`
  against a single port is refused saying so — each with the spelling that entry actually takes,
  rather than advice that would earn a second startup failure contradicting the first.

- **A connection string can read its credentials out of a Kubernetes secret: `${secret:<name>:<key>}`**
  ([#144]). The password a backing service needs no longer has to be written into
  `servicesources.local.json` beside the host and the port:

  ```jsonc
  {
    "backingServices": {
      "orders-db": {
        "source": "kubernetes",
        "kubernetes": {
          "service": "orders-pg-rw",
          "port": 5432,
          "context": "dev-west",
          "namespace": "orders",
          "connectionString": "Host=localhost;Port=${port};Database=orders;Username=dev;Password=${secret:orders-pg-app:password}"
        }
      }
    }
  }
  ```

  **The fetch is deferred, not synchronous.** Each placeholder becomes a parameter whose value is
  read when something first asks for it, rather than while the AppHost is being composed — so a
  developer who has not logged in to the cluster yet gets one failed parameter in the dashboard
  instead of an AppHost that will not start, and nothing runs `kubectl` on the path that local
  project resolution was deliberately moved off. The value is marked secret, so the dashboard masks
  it. Reading the same placeholder twice fetches once.

  **A secret holding the whole connection string works too**, which is the shape a hand-authored
  Sealed Secret usually has — there are no per-field keys to fall back on, and re-shaping one means
  re-sealing against the cluster's key and a commit to a repo a platform team often owns. Write the
  template as exactly one placeholder:

  ```jsonc
  {
    "backingServices": {
      "orders-db": {
        "source": "kubernetes",
        "kubernetes": {
          "service": "orders-pg-rw",
          "port": 5432,
          "context": "dev-west",
          "namespace": "orders",
          "connectionString": "${secret:orders-cs:connectionString}"
        }
      }
    }
  }
  ```

  Then the port-forward listens on the *same* port `port` names rather than an allocated one,
  because there is nothing in the template to substitute a local port into, and the in-cluster host
  the secret was written against — `orders-pg-rw`, `.orders`, `.svc`, or the fully qualified
  `.svc.cluster.local` — is rewritten to `localhost`. Giving up the allocated port is the real cost
  of the mode, so a local port already in use is refused by name up front rather than left to the
  tunnel's log — and, since there is then only the one number to match against, this mode is refused
  against a block that names its ports the same way `${port}` is: give it a single `port` instead.
  Two more things are refused rather than served quietly: a secret whose own port is not the one
  being forwarded — the tunnel follows `port`, not the secret, and unchecked the app would dial a
  port nothing serves while every resource reported healthy — and a secret that names the service in
  no form this can rewrite, which would otherwise reach the app still addressed at the cluster.
  Per-field placeholders stay preferred wherever the secret offers them.

- **`prepare` — a `"local"` checkout can bootstrap itself before its kind judges it** ([#118]). A
  managed checkout is assumed to be runnable the moment it is cloned, which is not true of a
  repository whose runnable artifact or data asset is produced by a script it commits and then
  gitignores. Such a checkout resolved cleanly and then failed, and nothing in the catalog could ask
  the repository to produce what it is perfectly capable of producing:

  ```yaml
  services:
    routing:
      repository: https://github.com/example/routing
      kind: java
      prepare:
        command: ["./prepare.sh"]
        windowsCommand: ["pwsh", "-File", "prepare.ps1"]   # optional; replaces command on Windows
        mode: oncePerCommit                                # the default | once | always | never
      java:
        jarPath: graphhopper-web-11.0.jar
        port: 8989
  ```

  The command runs inside the materialized checkout, with the checkout as its working directory and
  no shell in between, at the one point that works: after the working tree is complete and
  reconciled onto its configured `ref`, and before the kind is allowed to judge it — so a kind
  cannot reject a checkout for missing precisely the files the step was about to produce. It sits
  there on both resolution paths, and no kind knows it exists. `command` is a list rather than a
  string, so there is nothing to quote; a first element that looks like a path is confined to the
  checkout, and a bare name goes through `PATH`.

  **It runs once, not per start.** A hash of the resolved command and the commit it ran against is
  recorded — only on success — at `<checkout>/.git/servicesources-prepare.json`, which is invisible
  to the service repository's `git status` and dies with the checkout, so a deleted-and-recloned
  checkout re-prepares. `mode` picks how coarse the guard is, and the choice between `once` and
  `oncePerCommit` is the question "does the repository define this step?" rather than "how often":
  a bootstrap whose script the repository commits wants `oncePerCommit`, so a team bumping it
  reaches every developer, while one pinned by the catalog wants `once`, so a one-line README commit
  doesn't cost a four-minute graph import. `always` is for a command that decides its own work,
  which is what this delegates incremental rebuild to rather than approximating it. **Whatever the
  mode, the command has to be safe to re-run**: nothing is recorded for a step that failed halfway,
  so the next start runs it again against a checkout holding whatever the first attempt produced.

  On the run that creates the checkout under `UseDeferredCheckout()`, the step's output streams into
  the service's own resource log and the service carries a **Preparing** state while it runs, so a
  country-sized import reads as an initialization phase rather than as a hang — and a failure there
  costs that one service rather than the AppHost. Every other run reports to the AppHost's standard
  output — under `aspire run`, the documented way to start an AppHost, that means the CLI's own log
  under `~/.aspire/logs/` rather than the dashboard — **and a capped copy, its first and last lines
  with anything dropped between them marked as elided, also lands in the service's resource log**
  once the dashboard exists ([#214]), so the record still ends up where the service is even on a
  run the console alone would have hidden it from. **Ctrl-C during a cold checkout's bootstrap
  reaches the command's own process tree** on the run that creates it under
  `UseDeferredCheckout()`, so interrupting a long import there ends it rather than leaving it, and
  its children, running with no AppHost to belong to — composition has no token to hand the eager
  path, the one most AppHosts take by default, so Ctrl-C during every other run's bootstrap leaves
  the command orphaned instead ([#279]). There is no timeout: a legitimate bootstrap can take an
  hour.

  **`aspire publish` does not run it.** Publish composes the model, writes the manifest and exits,
  and a bootstrap produces what a service needs in order to *run* — so nothing in a manifest depends
  on it, and paying a multi-gigabyte download on every CI publish to emit one would be pure cost.
  The block is still validated there, so a typo'd mode or a command pointing outside the checkout
  still fails a publish; only the execution is gated. The skip is reported, because it has one
  consequence worth naming: the step runs *before* the kind judges the checkout, so a service whose
  committed files are not enough for its kind on their own — a generated `.csproj`, a generated
  project directory — is reported as missing them. Run the AppHost once, then publish.

  A service resolved through `local.path` **never inherits the catalog's block**: nothing establishes
  that the directory is even a checkout of the repository the catalog names, and it is the
  developer's own working tree. The catalog's block is ignored rather than rejected — it is the
  team's field and correct for every developer on a managed checkout — and a startup notice names
  the command that was not run, verbatim, so it can be pasted into `servicesources.local.json`. Any
  block declared there silences it, `{"mode": "never"}` included. That file can also override a
  catalog step per developer: `mode` on its own, or the `command`/`windowsCommand` pair replaced
  together.

  Not included, deliberately: no task runner, no ordering between steps, no cross-developer caching
  of what a step produced, no timeout, and no injected environment variables. One command, one
  marker, per service. See the
  [`prepare` section](docs/sources/repository.md#prepare-a-checkout-that-has-to-bootstrap-itself).

- **`AddBackingService()` — the database, broker or cache a service connects to, source-switched
  the same way the service is** ([#144]). A service usually depends on a database, and a developer
  wants the same choice for it that they have for the service: run it locally, or connect to the one
  already running. The AppHost declares it once, and each developer decides in their own
  `servicesources.local.json`:

  ```csharp
  var ordersDb = builder.AddBackingService("orders-db",
      local: () => builder.AddPostgres("orders-pg").AddDatabase("orders-db", "orders"));

  builder.AddService("orders")
      .Configure<IResourceWithEnvironment>(r => r.WithReference(ordersDb))
      .Configure<IResourceWithWaitSupport>(r => r.WaitFor(ordersDb));
  ```

  **Known limitation: that `WaitFor` stops meaning anything under `"direct"`** ([#220]). It waits
  properly under `"local"`, where a real database resource sits behind it. Under `"direct"` the
  resource is a connection string, which Aspire marks running as soon as the string is available, so
  the wait is satisfied at once and the consumer starts without the instance you pointed at having
  been checked. It does not hang and nothing fails; the ordering simply stops being enforced.

  Two sources ship in this release, configured under a new `backingServices:` section read through
  the same configuration layers as `services:`. `"local"` runs the factory the AppHost supplied and
  returns its result unchanged — it is the default, so a backing service with no entry runs as the
  AppHost reads. `"direct"` connects to a `direct.connectionString` the developer supplies, which
  covers both a database they started by hand and a cluster database published through an ingress:
  from the AppHost's side both are an address with no process to manage. A `"kubernetes"` source
  that opens a `kubectl port-forward` is the next stage of the same issue and is not in this
  release.

  There is no catalog side to this. A backing service is declared by the `AddBackingService()` call
  itself, so `servicesources.yaml` is untouched — and an AppHost that only connects to a database
  needs no catalog file at all. Local provisioning stays the AppHost's own code, because
  `builder.AddPostgres(...)` already expresses it better than catalog fields would; that also means
  it works unchanged for anything carrying a connection string, `AddRabbitMQ` and `AddRedis`
  included.

  **The resource your local factory returns must be named after the backing service**, and
  `AddBackingService` refuses it otherwise ([#200]). Aspire's `WithReference(...)` keys the
  connection string on the referenced resource's own name, which under `"local"` is whatever the
  factory built — so `() => builder.AddPostgres("pg").AddDatabase("orders")` behind a backing
  service called `orders-db` would give a consumer `ConnectionStrings__orders` locally and
  `ConnectionStrings__orders-db` under `"direct"`, moving the key the app reads when the developer
  switches, with only the app to report it. `AddDatabase("orders-db", "orders")` names the resource
  and the database separately. Casing counts: .NET folds it when reading configuration, but the
  environment variable itself does not, and this package runs JavaScript and Java services, where
  `process.env` and `System.getenv` are case-sensitive.

  A consumer that needs a particular key can still pin it from its own side —
  `WithReference(ordersDb, "OrdersDb")` gives `ConnectionStrings__OrdersDb` under every source. That
  is not a way around the rule: the exported shim takes the source alone, so a guest-language AppHost
  has no such argument ([#209]). That is this package's own gap and not a limit of guest languages —
  a project's `withReference` already accepts `{ connectionName }` from TypeScript — but until the
  shim offers the same, renaming the factory's resource is the one remedy every AppHost has, which
  is why it is the one enforced.

  **Write `direct.connectionString` as an address reached from outside Aspire.** It is handed on as
  written; nothing about it is rewritten. The case that catches people out is pointing `"direct"` at
  a container the same AppHost runs: the host and port the dashboard and `aspire describe` report
  for a container endpoint belong to Aspire's endpoint proxy, which lives only as long as that
  AppHost and is reassigned on the next start — not to the container's own published port.

  `direct.connectionString` is normally a literal, and **braces reserve nothing** — `Driver={PostgreSQL}`,
  `Server={host}\instance` and `PWD={secret}` all reach the app exactly as written, doubled braces
  included, so ODBC's own doubling rule stays intact: `PWD={pa}}ss}` is the password `pa}ss` and
  remains it. Placeholders open on `${`, which no connection-string dialect uses. `${port}` and
  `${secret:<name>:<key>}` are recognised, reserved for the sources that can resolve them, and
  rejected under `"direct"` with a message saying why; a malformed one fails at startup naming the
  backing service and the key, quoting the spelling you wrote, rather than reaching the app as text.
  A `${` begins a placeholder only when the word after it — up to the first `:` or `}`, or to the
  end — is *exactly* `port` or `secret`, in any casing. Equality rather than a prefix, so
  `${portal}`, `${secretariat}`, `${secrets:a}` and `${DB_PASS}` are text, which keeps a connection
  string working when something else in your toolchain expands `${…}`. What stays reserved is
  `${port}` and `${secret:…}` themselves, which cannot be written as literal text and have no
  escape; `$` is not otherwise special, so `$${port}` is available as one if anything ever needs it
  ([#207]).

  **Setting a template through an environment variable needs single quotes.** `${…}` is also what a
  POSIX shell, docker-compose and a GitHub Actions `run:` block expand, and double quotes do not
  protect it — they cover the `;` and not the `${`. A template that loses its placeholder that way
  arrives as a valid template with no placeholder in it, which nothing can report. The file,
  appsettings and user secrets are unaffected, and are where a template normally lives.

  A `source` of nothing but whitespace is refused rather than read as the default, the same way a
  whitespace *field* has been refused since `0.4.0` and for the same reason: it is the empty
  spelling that unsets a key, missed by a character. This also applies to a service's `source`,
  which previously reported having no source configured without mentioning the spaces that caused
  it.

  **Configuration that nothing reads is reported** ([#206]). A backing service with no entry
  legitimately runs locally, so an entry whose key matches no `AddBackingService()` call cannot be
  told apart at read time from one that was never written — a typo in the *key* (`orders_db` against
  `orders-db`) would silently revert that backing service to `"local"`, starting the container the
  developer was trying to avoid. Once the AppHost is composed the declared names are known, so this
  is warned about at startup, naming the entry and the declared name it resembles. A misspelled
  `backingServices` root key, which does the same to every backing service at once, is warned about
  the same way. Warnings rather than errors, because a shared file may legitimately carry entries
  for backing services only some configurations add; there is no opt-out.

  **The `services:` side of the same problem is warned about too** ([#215]). A `services` entry
  naming no service `servicesources.yaml` declares used to be silently skipped — a typo one edit from
  a real service name (`planning-fronend` against `planning-frontend`) bound, validated, and was
  never looked up, with nothing to say so. Reported at the same `BeforeStartEvent` point as the
  backing-service check above, naming the entry and the catalog name it resembles. A misspelled
  `services` root key is warned about the same way. Left out on purpose: an entry the catalog *does*
  declare but that no `AddService()` call adds is not silent today — `LocalCheckoutPrefetch` already
  reports the cost of cloning it speculatively — so that half stays with the over-cloning work it
  belongs to ([#217]). Warnings rather than errors, and again no opt-out, for the same reason as the
  backing-service side.

- **A service whose resource never runs is reported in the AppHost's own console** ([#150]). A
  `"local"` checkout that fails to compile used to produce nothing there at all: Aspire's build of
  a checkout is `dotnet run`'s own, so the compiler's output goes to that resource's console in the
  dashboard, and from the terminal the service simply never appeared. There is now one line per
  failing resource, naming the service, naming the state Aspire reported for it, and pointing at
  the dashboard:

  ```text
  fail: Aspire.Hosting.ServiceSources[0]
        Service 'orders' is configured as 'local' and its resource is not running: it reported
        'Finished' with exit code 1. This console does not carry that resource's output, so
        nothing here says why — its own console in the Aspire dashboard does, at the dashboard
        URL logged above. …
  ```

  Read off the resource's state rather than off any one failure path, so it covers a build that
  won't compile, a deferred clone that never landed, and a service of any source — not `"local"`
  alone. Reported for `FailedToStart` and for a terminal state with a non-zero exit code, one line
  per failing replica.

  It errs towards silence rather than towards a false alarm, since a channel that sometimes lies is
  one developers learn to ignore. Not reported: a terminal state whose exit code was never
  reported, an orderly Ctrl-C, a resource stopped from the dashboard, and `RuntimeUnhealthy` —
  which names an unreachable container runtime rather than a failed service, and which an AppHost
  started before its container runtime is up reports for every container-backed service before
  starting them all normally. It says only *that* the service isn't running: the output that says
  why belongs to the process Aspire launched, whose streams this package does not own. Needs no
  opt-in, and nothing about how a failure reaches the dashboard changes.

- **`withServiceConnectionString` takes a `connectionName`** ([#209]). A guest-language AppHost
  previously had no way to choose the environment variable a connection string arrives under — the
  exported shim's `WithReference` had no such argument, so the key always followed the referenced
  resource's own name. The only remedy was renaming that resource, which is not always available:
  an app whose configuration already reads a particular name, or a resource that is not the
  caller's to rename, had nothing to reach for. TypeScript now takes the same argument a project's
  `withReference` already does:

  ```typescript
  service.withServiceConnectionString(db, { connectionName: 'OrdersDb' });
  // ConnectionStrings__OrdersDb, regardless of db's own resource name
  ```

  `connectionName` is optional and defaults to the source resource's own name, matching today's
  behavior when omitted.

- **`withServiceHttpsEndpoint()` and `withServiceHttpEndpoint()`** ([#208]). The exported shim set
  covered environment, references, waits and args, but nothing let a guest-language AppHost declare
  an endpoint on the resolved service — every other shape has a TypeScript equivalent of
  `Configure<T>`, this one didn't. It becomes load-bearing the moment a deferred checkout is the
  default: Aspire reads endpoints from a launch profile while composing, and a first-run checkout
  that hasn't landed on disk yet has no launch profile for it to read, so nothing declares the
  endpoint unless the AppHost does.

  ```typescript
  builder.addService('common-auth').withServiceHttpsEndpoint();
  ```

  Like every shim here, it delegates to `Configure<IResourceWithEndpoints>`, so it inherits that
  method's skip-and-warn behavior for free: safe to write unconditionally, since a service a
  developer has switched to `url` or `kubernetes` in `servicesources.local.json` is skipped rather
  than misconfigured.

### Changed

- **`javascript.appDirectory` and `javascript.scriptPath` are now confined to the checkout by the
  same lexical check as `project`, `prepare.command` and every `java.*` path** ([#235]). They used
  to run a resolved check of their own — `Path.GetFullPath` followed by a root-prefix comparison —
  which disagreed with the lexical one in three ways, all now gone: an absolute value resolved and
  was reported as merely "outside the checkout" rather than named as absolute; a path segment made
  only of dots and spaces (see [#241]) was never checked here, so it reached these two paths where
  every other confined path already refused it; and a value written with `\` separators was never
  normalized, so `appDirectory: src\frontend` resolved to a single oddly-named directory on Linux
  and macOS instead of `src/frontend`.

  **One behavior actually narrows.** The resolved check could accept an `appDirectory` that climbed
  out of the checkout and back into it — `../REPONAME/web`, where `REPONAME` differs from the
  checkout's own directory name only in case, resolving to the same directory on a case-insensitive
  filesystem. The lexical check counts depth without resolving anything on disk, so it refuses any
  leading `..` outright and cannot distinguish "climbed out and back" from "climbed out and stayed
  out". A catalog that relied on this should name the sibling by relative segments that never leave
  the checkout, or move the app into it.

  `scriptPath` keeps its own anchoring: it may still climb out of `appDirectory` into a sibling, as
  long as the combination stays inside the checkout as a whole — the same way `java.jarPath` is
  allowed to climb out of `java.workingDirectory`.

- **A `kubernetes` `context`, `namespace` or `service` with surrounding whitespace is now refused**
  ([#236]). These values are handed to `kubectl` exactly as written, so a leading or trailing space
  is part of the name it looks for: `--context " dev-west"` matches no context, and a padded
  namespace is looked up as a namespace that cannot exist. `context` and `namespace` are covered on
  both sources — a service's `kubernetes` block and a backing service's — because fixing one and not
  the other would be worse than fixing neither. `service` is a backing-service key only; a service
  takes its Service name from `servicesources.yaml`, which this check does not read.

  **An AppHost whose file carries one of these now fails to start, where it used to start and fail
  later** in `kubectl`'s own output in the dashboard. The message names the entry, the key, the value
  with its whitespace spelled out, and the spelling to write instead.

  **Nothing is trimmed for you, deliberately.** A kubectl context name is an arbitrary key in your
  own kubeconfig, so `" padded "` can name a context that really exists — `kubectl config
  set-context " padded "` succeeds. Silently trimming it would select a *different* context, and so
  a different cluster, a different user entry, and whatever credential plugin that entry names,
  without saying so. If yours really is named that, `kubectl config rename-context` is the way out,
  and the message says so.

  `connectionString`, `local.path` and a `prepare.command` argument are untouched, where whitespace
  may be part of the value. Whitespace *inside* a value is untouched too: a context named
  `my dev ctx` is legal and still works.

- **A `"local"` service with a non-`dotnet` kind now waits for its checkout before its options block
  is checked** ([#63]). `AddService()` used to reject a typo'd `java:` or `javascript:` block
  without waiting for any clone to finish; `Validate` needs the checkout to judge the block's paths
  against, so it now runs after it. Two visible consequences, for every such service rather than
  only the first: a service that is *both* misconfigured *and* pointed at a repository that cannot
  be reached reports the clone failure instead of the configuration error, and on a cold clone you
  wait the clone out before being told about the typo. A bad block on the *first* `AddService()`
  also no longer stops the speculative clones: they used to be started just after `Validate`, so
  aborting there meant nothing was cloned at all, and they now start before the block is parsed —
  visible only as checkouts left on disk by a run that failed. An unregistered or misspelled `kind`
  is unaffected — that lookup needs no working tree and still runs first — as is `dotnet`, which
  has always checked its `project` file against the resolved checkout.

- The `java` and `javascript` kinds report a path missing from the checkout — `workingDirectory`
  and the `mvnw`/`gradlew` wrapper for `java`, `appDirectory`, `scriptPath` and `package.json` for
  `javascript` — from `Validate` rather than from `Resolve` ([#63]). Same messages, same
  `AddService()` call, one step earlier: the service is never partly built. Under
  `UseDeferredCheckout()` nothing moves — those checks still run after the clone lands, as the
  service's resource state.

- A commit merged into a release branch is built, tested and packed, as one merged into `main`
  already was. `preview.yml` — renamed *Post-merge build*, since publishing is no longer all it
  does — now triggers on `push` to `release/**` too. What a PR's checks run against is the
  branch's tip merged with the base; what a squash merge lands is a different commit, and on a
  branch heading for a tag that is the commit the release is cut from. Publishing stays
  `main`-only: a release branch off `v0.4.0` versions as `0.4.1-alpha.0.N`, the same shape `main`
  carries until its next tag, and the preview feed orders versions without regard for which
  branch produced them. `RELEASING.md` records what each workflow does on such a branch.

- **A path where a segment is nothing but dots and spaces is now refused, naming the segment**
  ([#241]). `"..."`, `".. "`, `". "` and `" .."` matched neither `"."` nor `".."` exactly, so the
  confinement check counted each as an ordinary directory. Every path it governs is affected —
  `project`, `prepare.command`, and `java.workingDirectory`, `java.jarPath` and `java.wrapperPath` —
  because they share one implementation.

  **What to change if this breaks your catalog.** The refusal names the segment and what still
  works:

  ```
  Service 'orders': project '.../Api.csproj' has a path segment '...' — a segment made only of
  dots and spaces does not mean the same thing on every platform: it is an ordinary directory name
  on Linux and macOS, while Windows removes trailing dots and spaces from the end of a path, so as
  the last segment it is erased and the path names the directory above it instead. Rewrite that
  segment — if it names a real, committed directory, rename the directory itself, not just this
  value. '.' and '..' are unaffected, and a segment with anything left after its trailing dots and
  spaces ('orders.') is fine.
  ```

  In practice the value is a typo — most often a stray space after `..`, as in `src/.. /Api.csproj`,
  which is why the message quotes the segment back: a trailing space is invisible in a terminal and
  in most editors. A repository that genuinely commits a directory named `...` and points `project`
  at it did resolve on `0.4.0` and now does not; the message says to rename that directory rather
  than only editing the catalog entry.

  **Why refuse a name the filesystem accepts.** Per Microsoft's [path normalization
  rules](https://learn.microsoft.com/dotnet/standard/io/file-path-formats), Windows removes all
  trailing dots and spaces from a path that does not end in a separator — from the end of the
  *path*, not from every component — and otherwise leaves a segment of three or more dots alone,
  it being "a valid file/directory name". So one written value means two things: an ordinary
  directory on Linux and macOS and mid-path on Windows, and erased as the last segment on Windows,
  where the path then names the directory above it. `servicesources.yaml` is shared across a team,
  and a value whose meaning depends on who opens it is worth refusing on all of them — the same
  reasoning [#224] gives for judging a service name lexically rather than resolving it, and the
  same `TrimEnd` test, now shared between the two rules so they cannot drift apart.

  **No claim is made that this closes an escape**, and the check is not a security fix. Trimming
  happens after `.` and `..` are evaluated, so a trimmed segment is not re-read as a parent
  reference; this repository has no Windows leg to settle the point either way, and the honest
  description is that the depth accounting was wrong rather than exploitable. `.` and `..` keep
  their meanings exactly, so `src/../Orders.csproj` is accepted as before, and a segment with text
  left after its trailing dots and spaces (`orders./Orders.csproj`) is an ordinary directory on
  every platform and still resolves.

  A path that genuinely climbs out keeps its own separate message: `../Evil.csproj` is a *quantity*
  mistake and still reports that it points outside the checkout, while this is a *spelling* mistake
  whose value may well name a file sitting inside it. Telling the second developer their path
  "points outside the service's checkout" said something untrue about the platform they were
  running on.

- **A managed checkout no longer inherits the AppHost repository's Maven configuration either**
  ([#124]), the guest-language follow-up to [#119]'s MSBuild/NuGet barriers. Maven finds its
  multi-module project root by walking up for the nearest ancestor `.mvn` directory, so a jar-run
  Java service (one with no `mvnw` of its own to stop the walk first) could pick up your
  repository's `.mvn/maven.config`, `jvm.config` or `extensions.xml`. `.servicesources/` now also
  gets an empty `.mvn/` directory. Unlike the other six barriers, there is nothing in it to keep in
  sync, so it is created once and then left alone, including anything a service or a developer
  later adds inside it.

  **pnpm, Yarn, Node's own module resolution and Gradle are not fixed by this issue** (npm's own
  `.npmrc` was never actually a leak — see the README for why), and the README now says why the
  other four aren't either. pnpm looked barrierable the same way — the nearest `pnpm-workspace.yaml`
  wins — but a `packages: []` file at `.servicesources/` doesn't terminate the walk; it makes
  `.servicesources` a workspace root with nothing in it, and `pnpm install` inside the checkout then
  silently installs nothing at all rather than failing loud or leaking config. Yarn Berry merges
  rcfiles from every ancestor instead of stopping at the nearest one, and Node's `node_modules`
  resolution walks every ancestor with no terminator — a dependency your repository happens to have
  installed above the checkout can resolve into a service that never declared it, passing on your
  machine and failing only in the service's own CI. Gradle's settings-file search is the one
  exception that already fails loud, naming the fix, when it hits a host repository's
  `settings.gradle`. See the README's "Some JavaScript and Gradle leaks can't be barriered"
  section.

### Fixed

- **A field misspelled at a service entry's root now names the field it was reaching for**
  ([#182]). Spelled correctly, a field written flat at the entry root is walked through the move
  into its block: *'path' is not a valid key here. It belongs in the 'local' block: `"orders": {
  ..., "local": { "path": ... } }`.* One letter off, it fell off a cliff — *'pth' is not a valid
  key. Valid keys are 'container', 'kubernetes', 'local', 'source', 'url'* — a list that could
  never contain `path`, because the keys valid at an entry's root are `source` and the block names,
  and `path` is a field one level down. The reader got five words, none of them the answer, and no
  hint the key existed at all. It now reads *'pth' is not a valid key here. Did you mean 'path', in
  the 'local' block: `"orders": { ..., "local": { "path": ... } }`?*

  This matters most now: `0.4.0` moved every field out of the entry root and into a block named for
  its source, so "a field written flat at the entry root" is the shape of every file written
  against an earlier version — and the shape a developer retyping one gets wrong.

  The tolerance scales with the length of the field being matched: one edit for a name of four
  letters or fewer, two for anything longer. Two edits from `ref` or `tag` reaches a large part of
  the alphabet, so a flat tolerance would confidently misname fields, which is worse than the list
  — the list is at least true. So `schma` is answered with `scheme` and `namspce` with `namespace`,
  while a key two substitutions from a three-letter field is still answered with the list. The same
  misspelling *inside* a block keeps its own message, which already prints that block's two to four
  valid keys, one of which is the answer.

  A swapped pair of letters counts as **one** edit, not two, which is what puts a transposition
  inside a short field's tolerance: `paht`, `prot`, `tga`, `erf` and `rul` are answered with `path`,
  `port`, `tag`, `ref` and `url`. Charging two for it left the commonest typo of the most-typed
  fields getting the bare list while `pth` — a dropped letter in the same word — was walked to the
  answer, and nothing about the rule explained the difference. It does not widen what a
  *substitution* reaches: two substitutions in a short name still get the list.

  One knock-on where the same rule is used on the file's root key: `serivces` is now a one-edit
  misspelling of `services` rather than a two-edit one, so a file carrying both `serivces` and
  `service` has two equally close candidates instead of a clear winner. The message names the
  ordinally first, as it already did for any exact tie, so it stays the same on every run.

- **A `"url"`-sourced service's refusal messages no longer echo the credentials in the URL they
  quote back** ([#258]). Both the "not a valid absolute URL" and the wrong-scheme refusal echo the
  configured value so a developer with several services knows which one is being refused, and a
  URL is where userinfo lives — pointing a `"url"` service at a Redis or AMQP endpoint is an
  ordinary mistake, and those URLs carry credentials as a matter of course. Neither redacted it;
  both now do.

### Documentation

- **The trust model a resolved service runs under, now in `SECURITY.md`** ([#225]). A catalog entry
  is an instruction to fetch and execute code the service repository controls — `prepare.command`,
  MSBuild's evaluation of the checkout's own `.targets` files under `kind: dotnet`, `package.json`
  lifecycle scripts under `kind: javascript`, and `kind: java`'s own wrapper script — reviewed by
  people who are often not this AppHost's own team. Pinning `defaultRef`/`local.ref` to a commit SHA
  is the lever that turns that into a reviewed checkout, and the README and `SECURITY.md` now both
  say so next to those fields. Also newly stated: a warm managed checkout is never moved on your
  behalf, so under `prepare`'s default `oncePerCommit`, `git pull` in a service checkout — not
  anything that reads as approving code execution — is what causes its `prepare` step to run again
  on the next AppHost start; and that the existing `local.path` consent notice is drawn on blast
  radius, not provenance, so it says nothing about a managed checkout's own `prepare` step. Nothing
  in the package changed.

## [0.4.1] - 2026-09-05

A patch on top of `0.4.0`, cut from the `release/0.4.x` branch off the `v0.4.0` tag rather than
from `main`: `main` has moved on to changes a patch must not carry. One configuration stops
working, and it is the `project` fix that stops it — see **Changed**. The service-name fix below
turns away no catalog that ever started: those names were already refused, one clone later, by
Aspire's own resource-name validation.

### Changed

- **A `project` that points outside the service's checkout is now refused at composition** ([#222]).
  The other side of the **Fixed** entry below, and the one nothing warns you about: a catalog whose
  `project` is an absolute path (`/home/dev/shared/Api.csproj`, `C:\repos\Api.csproj`) or climbs out
  of the checkout (`../../shared/Api.csproj`) **resolves and builds in `0.4.0`** if that file exists.
  Those AppHosts now throw a `ServiceSourcesConfigurationException` naming the service and the key,
  at `AddService()`, before any clone. Nothing fails to build to warn you — the value is read at
  composition — so if a catalog entry points `project` outside the checkout deliberately, the fix is
  to give that project a service entry of its own, naming the repository that actually holds it. A
  `project` resolving inside its checkout is unaffected, which is every catalog the README describes.

  A `kind: dotnet` entry with no `project` at all is now refused there too, rather than resolving to
  the checkout directory and being reported later as a `.csproj` that is not there — as a missing
  file on the eager path, and only after the clone had been paid for on the deferred one. Such a
  service could never start, so nothing that ran before stops running; what changes is that it is
  named as a required key at `AddService()`, on both paths, before any clone.

### Fixed

- **A `project` that points outside the service's checkout is refused rather than built** ([#222]).
  `project` was the one path a catalog names that was never confined to the checkout it is read
  against. `Path.Combine` gives no confinement of its own — it discards the checkout root outright
  for a rooted value, and does nothing about `..` — so `project: /home/dev/other/Evil.csproj` or
  `project: ../../../Evil.csproj` resolved to a file outside the clone, which the AppHost then
  handed to `AddProject`, where MSBuild evaluates it: a `.targets` import or an inline task away
  from running code the catalog never described. Both the eager path and the deferred registration
  did the same bare combine; both now go through the lexical confinement `java.jarPath` has always
  had, in one place they share, so the two cannot come to different conclusions about the same
  value. (`javascript.appDirectory` is confined too, but by a resolved check of its own rather than
  by this one.) An absolute path is reported as absolute and a climbing one as pointing outside the
  repository, and neither reaches MSBuild.

  Consistency and defence in depth rather than a boundary that moves: `kind: dotnet` builds the
  checkout's own code regardless — nobody crosses a line here who was not already across it. What
  is fixed is that the rule the codebase states for every other path a catalog names no longer has
  a hole in it, and that the hole was on `dotnet`, the kind most catalogs use. A `project` resolving
  inside its checkout keeps resolving to the same file; the catalogs that stop working are named
  under **Changed** above.

  The check is lexical, so it needs no working tree and runs in front of the clone rather than after
  it. A service whose `project` climbs out is refused at composition on both paths, without the cold
  clone the eager path — the default, deferral being opt-in — would otherwise pay for first.

  Three smaller things fall out of using the shared check. A rejected path now says it was rejected
  for leaving the checkout, where the old message claimed the file *was not found under* the
  checkout — untrue on precisely these inputs, since it was never looked for there. `project`
  accepts Windows separators on Linux and macOS the way every other confined path does, so
  `project: src\Orders.Api\Orders.Api.csproj` resolves instead of becoming one oddly-named path
  reported as missing. And a `project:` written with nothing after it is reported as the missing
  required key it is, naming the service: YamlDotNet parses an empty scalar as null rather than as
  `""`, which in `0.4.0` reached `Path.Combine` and came back as an `ArgumentNullException` naming
  neither.

- **A service name is no longer able to place its checkout outside `.servicesources/checkouts/`**
  ([#224]). The name is used verbatim as the directory the clone goes into, so one containing `..`
  put the checkout somewhere else — outside the ignore file and the build-barrier files this
  package writes into that directory precisely to keep a checkout out of the AppHost's
  source-control status and out of its build settings. The name is now required to be a single
  directory name of its own: no `/` or `\` separator, no `:`, and not a name made only of dots and
  spaces. A well-formed name is unaffected.

  Two routes reached it, and neither was checked. The speculative prefetch enumerates the keys of
  `servicesources.local.json` directly and never saw any validation at all; it now skips a key it
  cannot use rather than reporting it, matching the filters either side of it — speculation about
  a service the AppHost may never mention must never be what fails an `AddService()` call. The
  ordinary `AddService(name)` route looked safe on the strength of Aspire's `[ResourceName]`
  attribute, but that is an analyzer attribute, and the runtime validation behind it happens when
  the resource is added to the application model — which is *after* the checkout it needs has been
  cloned. Both now go through one refusal, in the function that builds the path, which names the
  service and the two files to rename it in.

  The rule is deliberately lexical rather than a resolved path comparison, and rejects `".. "`,
  `"..."` and `". "` as well as `"."` and `".."`. Windows strips trailing dots and spaces from a
  path component, so none of those is a directory of its own there — what such a name resolves to
  is never a checkout by that name. On Linux and macOS each is an ordinary directory name. Judging
  them the same way everywhere keeps one verdict for a file a whole team shares, and keeps the
  Windows-only cases testable on Linux.

  Reaching either needed write access to `servicesources.yaml` — which is committed, shared, and
  as trusted as the AppHost's own source — together with a matching entry in the developer
  configuration, which can equally arrive from `appsettings`, user secrets, an environment variable
  or the command line. So this is hardening rather than a hole reachable from outside. Found during
  a security review.

## [0.4.0] - 2026-09-03

### Breaking

- **Each source's settings move into a block named for that source in `servicesources.local.json`**
  ([#161]). A field written directly on a service's entry is no longer read, and is reported rather
  than ignored. Move each entry's fields under the source they belong to:

  ```json
  { "services": { "orders": { "source": "local", "path": "/src/orders" } } }
  ```

  becomes

  ```json
  { "services": { "orders": { "source": "local", "local": { "path": "/src/orders" } } } }
  ```

  `source` itself is unchanged, so pinning a source from the environment —
  `ServiceSources__Services__orders__Source=container` — needs no edit. Overriding a *field* from a
  higher layer gains the block segment: `ServiceSources__Services__orders__Local__Ref`.

- **`git` on `PATH` is now required for a managed `"local"` checkout** ([#85]), and `LibGit2Sharp`
  is gone from the package. Clone, fetch and checkout shell out to the `git` executable, the same
  "a tool you already have" trade the `"kubernetes"` source makes with `kubectl`. Install `git` 2.7
  or newer; a service pointed at your own directory with `path` needs none. In exchange, about
  **23 MB of `runtimes/`** leaves every consumer's build output, plus 32 MB in `~/.nuget/packages`.
  Nothing in `servicesources.yaml`, `servicesources.local.json` or the public API changes.

- **Core and both satellite packages have to move together** ([#79]). A satellite pins core to its
  own minor, so an AppHost that references core and a satellite separately cannot take core `0.4.0`
  while holding a `0.3.x` satellite: restore fails with `NU1107`. The bound shipped in `0.3.0`, and
  `0.4.0` is the first minor to cross it. Move both, or drop the core reference and let the
  satellite bring core in for you.

### Added

- **`servicesources.local.json` can be overridden without editing it** ([#69]). The per-developer
  source selection is now read through the AppHost's own `IConfiguration`, with the file registered
  as the *lowest*-precedence source in the standard chain under the key
  `ServiceSources:Services:<service>`. `appsettings.json`, `appsettings.{Environment}.json`, user
  secrets, environment variables and the command line all override it, so a single run can pick a
  different source — `ServiceSources__Services__orders__Source=url dotnet run` — and CI can pin
  every service from the environment with no file present at all. Named profiles come from the same
  mechanism: `appsettings.Cluster.json` plus `--environment Cluster`. The file is authored exactly
  as before and keeps its own `services` root on disk, but its per-entry shape does change in this
  release — see the [#161] entry above. It joins the chain on the first ServiceSources call the
  AppHost makes, so reading these keys yourself does not depend on how many services precede it
  ([#171]).

- **A malformed entry fails every `AddService()` call, not just the one that read it** ([#161]). The
  developer configuration is read once per builder and the result reused. Only the configuration
  error is remembered: an `IOException` from a file something else held open for a moment is left
  for the next caller to retry.

- **A deferred cold checkout shows the clone's own progress** ([#131]). A `"local"` service whose
  checkout is deferred used to sit in `Checking out` for however long its repository took, with no
  way to tell a slow clone from a stuck one. The State column now carries git's own account of it —
  the phase, that phase's percentage, and the bytes transferred while a pack is arriving
  (`Receiving objects 48% · 18.54 MiB`) — and every line git writes reaches the service's console
  logs. Needs no opt-in beyond `builder.UseDeferredCheckout()`. Silence is normal: git reports no
  progress for work that finishes inside its own delay threshold, and none at all for a clone from a
  local path, so a small repository can go from `Checking out` straight to running. A prefetched
  clone on the eager path now runs under `--progress` too, so a failure carries the lines git wrote
  before it.

- **`builder.UseDeferredCheckout()` moves a cold `"local"` checkout past AppHost startup**
  ([#130], [#159]). Opt-in, off by default. A `"local"` service whose managed checkout does not
  exist yet is registered against the path that checkout will have, held back with Aspire's
  explicit-start behaviour, cloned while the AppHost runs, and started once its checkout lands. The
  dashboard comes up immediately instead of after every clone, and a clone that fails costs one
  service rather than the whole AppHost. All three `"local"` kinds that own a managed checkout are
  covered — `dotnet`, `java` and `javascript`.

  The caveat is the `dotnet` kind's, and it is why the call is opt-in: Aspire reads a project's
  launch profile during composition, when a deferred service has no repository on disk.
  **Environment is restored** once the clone lands — the profile's `environmentVariables` are
  applied before the resource starts, and only where the AppHost has not already set the same key,
  so a deferred service does not run as `Production` while every warm run of it runs as
  `Development`; `DOTNET_ENVIRONMENT` and `DOTNET_LAUNCH_PROFILE` are set as Aspire sets them on a
  warm run. **Endpoints cannot be restored**, since ports are allocated during composition, so
  declare any you need:

  ```csharp
  builder.UseDeferredCheckout();

  var orders = builder.AddService("orders").WithHttpEndpoint();
  ```

  A service that declares none is *not* refused: the landed profile is read after the clone and a
  shortfall reported then, quoting the `applicationUrl` it found and what to add. The line above is
  correct on a warm checkout too.

  Nothing else about a run changes: a checkout that already exists takes the eager path, as do
  `path` overrides, and `aspire publish` and manifest generation clone first as they always have. A
  satellite registering its own kind opts in through `ILocalResourceKind.ResolveDeferred()` and
  `SupportsDeferredCheckout(rawConfig)`, both of which default to declining — the README documents
  the pair. `appType: node` and `appType: bun` are deferred only when the catalog guarantees a
  `package.json` (`runScript` is set, or `packageManager` names one); every other `appType` is
  deferred unconditionally.

- **`GetServiceEndpoint()`, a portable way for a consumer to name a resolved service's endpoint**
  ([#160]). The endpoint *name* a service exposes was decided by whichever source resolved it, so a
  consumer's `GetEndpoint("https")` resolved only while that service happened to sit on a source
  that produced an `https` endpoint. Switching one service from `"local"` to `"kubernetes"`
  therefore broke an unrelated consumer, and broke it late — a `FailedToStart` on the **consumer**,
  naming a service the consumer never changed. `GetServiceEndpoint()` asks for *the* endpoint the
  service exposes — `https` if there is one, else `http`, else its only endpoint — and survives a
  source switch. It is exported to Aspire's Type System as `getServiceEndpoint()`, so a
  guest-language AppHost has the same spelling. `GetEndpoint("<scheme>")` keeps working and stays
  the right call for an endpoint you added yourself; the README says which to reach for.

- **`scheme` on the `kubernetes` and `container` config blocks** ([#160]). Both hardcoded `http`,
  which was not merely a naming choice: `kubectl port-forward` is a byte-transparent TCP tunnel, so
  a pod serving TLS is reachable at `https://localhost:<port>` and a consumer handed an `http://`
  URL for it cannot connect at all. Set `scheme: https` in `servicesources.yaml` and the service
  exposes an endpoint named `https` whose URL says so; it defaults to `http`. For `"kubernetes"` a
  developer can override it in `servicesources.local.json` alongside a `port` override; for
  `"container"` it is catalog-only, exactly as `container.port` is. Certificate hostname validation
  is the one thing a tunnel cannot fix, and the README says so.

### Changed

- **A `kind` handler that declines deferral late now clones in turn rather than in parallel**
  ([#76]). Only affects third-party `ILocalResourceKind` implementations; no AppHost change, and
  neither built-in satellite is affected. Returning `null` from `ResolveDeferred` after
  `SupportsDeferredCheckout` answered `true` is still honoured — what changed is the price. The
  checkout prefetch now acts on `SupportsDeferredCheckout` and leaves such a service out of the
  clones it starts ahead of demand, so a late decline is cloned inline, alone, on the
  `AddService()` thread. Nothing breaks: the service still resolves and still starts. A kind that
  can decide from its options block alone should answer in `SupportsDeferredCheckout`, where the
  answer is free.

- **A malformed entry fails the AppHost even when nothing uses that service** ([#161]). Key
  validation moved from `AddService()`, which only ever saw the services an AppHost asks for, to the
  point the configuration is read, which sees every entry in it. An unknown or misplaced key in an
  entry no `AddService()` call names now stops the run, where before it waited for the day that
  service was added — deliberate, because the checkout prefetch clones `local`-sourced entries
  nothing has asked for yet (see [#76]), so a typo used to buy a clone. A key whose *shape* is wrong
  is reported on the same walk. Validation stays shape-only and never consults `servicesources.yaml`,
  so an entry naming a service the catalog does not describe still loads, and is still reported by
  `AddService()`.

- **A blank value means "no value", not an empty string** ([#161]). Every string field inside a
  service's blocks is read as absent when it is blank or whitespace, which is what makes
  `ServiceSources__Services__orders__Local__Path=` a working *unset* for a field a lower layer
  configured — configuration can add a key but never remove one, so blanking it is the only gesture
  available. `int?` fields were the only ones behaving this way before. One consequence worth
  knowing: `"url": ""` under `source: url` falls back to the catalog's `url.url` instead of failing
  with "no url configured".

- **A missing `servicesources.local.json` is no longer an error by itself** ([#69]). It used to fail
  immediately, naming the path; now that the file is one layer of a chain, its absence is ordinary,
  so the failure moved to the point where a service genuinely has no source. Two errors are raised
  there instead of one: "nothing is configured anywhere", which names the key, the file path it
  looked for and every source consulted, and "this service has no source", which names
  `ServiceSources:Services:<service>:source` and the environment variable that would set it.

- **SSH repository URLs now work** ([#85]). `git@host:org/repo`, `host:org/repo` and `ssh://...`
  were previously refused at resolution time with a message pointing at the HTTPS equivalent,
  because LibGit2Sharp's bundled binaries had no SSH transport. They are now handed to `git` as
  written and resolved by your SSH agent and `~/.ssh/config`. Because nothing may block the AppHost
  on a prompt, SSH runs with `BatchMode=yes` unless you set your own `GIT_SSH_COMMAND`: an
  un-agented passphrase-protected key, or a host not yet in `known_hosts`, fails immediately rather
  than waiting. Connect once by hand to settle either.

- **Credential resolution is `git`'s own** ([#85]). Every `credential.helper` you have configured is
  consulted by git exactly as it is for a `git clone` you type yourself, so helper ordering, per-URL
  config and `credential reject` all behave as git documents them.
  `SERVICESOURCES_GIT_USERNAME`/`SERVICESOURCES_GIT_TOKEN` are supplied as a helper of last resort,
  so they never override one you configured; if a configured helper's credential is refused, the
  command is re-run once with those helpers cleared so the environment token still gets its turn.
  The per-process credential cache is gone, so a rotated token takes effect on the next resolution
  with nothing to clear.

- **`ServiceSourcesConfigurationException` prints as its message, not as a stack dump** ([#125]).
  These are raised from `AddService()` and normally end the AppHost unhandled, so the runtime's
  rendering of them *is* the error output — and it buried the sentence naming the fix under three
  nested inner-exception blocks and a stack trace per level, about thirty lines for a failed private
  clone. `ToString()` now prints the message plus one `caused by:` line per cause, and names
  `SERVICESOURCES_FULL_ERRORS=1` whenever it dropped anything; set that for the runtime's complete
  dump. `Message`, the `InnerException` chain and `StackTrace` are untouched, but anything logging
  one of these exceptions logs the summary unless that variable is set.

- **A clone or fetch that never resolved a credential says so** ([#125]), instead of reporting
  authentication as the likely cause. When no credential helper yields anything and neither
  `SERVICESOURCES_GIT_TOKEN` nor `SERVICESOURCES_GIT_USERNAME` is set, `git` falls through to asking
  a human and finds prompting disabled (`could not read Username for '<host>': terminal prompts
  disabled`) — a client-side dead end that never reached the host, so blaming a rejected token sent
  developers hunting for one they never had. The usual real cause is a credential helper that
  resolves in your shell but not in the environment the AppHost process inherits. A failure that did
  carry a credential keeps the old wording.

- CI type-checks the TypeScript export surface on every PR ([#88]). `samples/DemoAppHostTypeScript`
  regenerates its Aspire Type System SDK from the branch's own source tree — `aspire.config.json`
  resolves this package from `src/`, not from a published version — and compiles it under strict
  `tsc`, against a pinned Aspire CLI. Nothing else here compiles what these packages export to
  guest languages: the export test asserts the `[AspireExport]` attribute is *present*, and
  `aspire restore` exits 0 even when the TypeScript it just wrote does not compile.

- Smoke tests cover the configuration layers and the `"local"` source ([#180]), so the precedence
  chain [#69] introduced is exercised end-to-end rather than only in unit tests.

### Fixed

- **`UseDeferredCheckout()` stops the AppHost cloning `"local"` services it never adds** ([#76]).
  The speculative checkout prefetch could not know which services an AppHost would add, so every
  `"local"` entry with no checkout yet was cloned on the first `AddService()` call: a config listing
  ten `"local"` services in front of an AppHost that adds two paid eight cold `git clone`s, and the
  only remedy offered was to trim the file. A service that would be deferred if it were added is now
  left out of the speculative set and clones itself when it is added instead. Deferral being off, or
  refused (publish mode, a kind that cannot build its resource without reading the repository),
  keeps the old speculative clone, which is what stops cold clones running one after another on the
  composition thread — the tax [#2] removed.

  Two other entries left the speculative set with it, neither ever cloned into: a checkout that
  already exists, and a `local.path` override. So the unused-checkout notice is now about clones
  that were actually paid for, where before a stale `path` override for a service the AppHost never
  adds was reported at startup as a checkout that had failed.

- **A `WaitFor` on a `"url"`-sourced service no longer hangs the consumer forever** ([#170]). Aspire
  honours a wait by watching the waited-on resource until it reports `Running`, and a `"url"`
  service has no resource for Aspire to run — so nothing ever published a state, and a consumer that
  wrote `.WaitFor(service)` sat in `Waiting` for the life of the run, with no error and no timeout.
  The resource now declares Aspire's `IResourceWithoutLifetime`, which Aspire's wait machinery
  filters on, so the wait is **dropped rather than satisfied**. `WaitFor`, `WaitForStart` and
  `WaitForCompletion` are all covered, as is the `WaitForStart` that `AddConnectionString` adds on
  the AppHost's behalf. A **container** consumer that only waits on a url-sourced service now starts
  too, where before it failed with a bare `FailedToStart` and nothing logged; one that
  `WithReference`s it is still refused up front, as before ([#58]). Each dropped wait is reported in
  the same startup warning as the service's skipped `Configure` calls, naming the call and the
  consumer (`skipped WaitFor from 'storefront'`).

  **Read before upgrading:** a `WaitFor` on a service that resolves `"url"` now starts the consumer
  immediately, and does not check that the URL is reachable. It regains its full meaning the moment
  the service is switched back to a source that runs locally. Every other source is unchanged.

- **A blank `path` no longer turns the AppHost's own directory into the service's checkout**
  ([#161]). An empty `path` — written that way, or blanked from a higher layer — resolved through
  `Path.GetFullPath("", appHostDirectory)` to the AppHost directory itself, which was then adopted
  as the checkout and used with no clone and no fetch, so the service ran against whatever happened
  to be there. A blank `path` is absent, and the service gets its managed checkout.

- **A service whose entry names no source says so** ([#161]). An entry carrying only its blocks, and
  one whose `source` a higher layer blanked, both bind `source` to the empty string and were
  reported as `has source '', which is not implemented yet` — pointing at a missing feature rather
  than at the entry. Both now raise the same "has no source configured" error as an entry that is
  absent altogether, which names the key, the file and the environment variable that would set it.

- **A `source` is matched the way every other key in an entry is** ([#161], [#167]). Service, block
  and field names all arrive through `IConfiguration`, which compares keys case-insensitively; the
  source value was compared ordinally, so `ServiceSources__Services__orders__Source=Local` was
  reported as `has source 'Local', which is not implemented yet` — naming a missing feature rather
  than the capital L. All four source names now match in any casing, and the unknown-source message
  is reworded to name the sources that do exist. A service spelled `"Local"` also used to be dropped
  from the prefetch's set of clones and cloned alone. `kind` names stay case-sensitive with their
  "did you mean" hint, since those are an open registry satellite packages contribute to.

- **A service entry written as a value instead of a block is reported, not dropped** ([#161]). The
  likeliest slip in moving off the flat shape — `{ "services": { "orders": "local" } }`, the old
  shortest entry with the `source` key left off — carries no keys to check, so it passed validation,
  bound to null and was dropped by the dictionary binder, and the run failed with
  `'ServiceSources:Services' is empty in every configuration source`, of a file that plainly named
  the service. It is now refused with the rest of the entry's checks, and a value naming a source is
  answered with the key it belongs under.

- **A value that cannot bind to its field is reported as a configuration error** ([#161]). A `port`
  written as `"abc"`, or blanked with a space rather than left empty, reached the binder and
  surfaced as `InvalidOperationException: Failed to convert configuration value at '…' to type
  'System.Int32'` — from a layer nothing treats as a configuration problem, and naming a CLR type
  rather than the field. It is now refused at read time, saying what the field takes. A whitespace
  value gets an answer of its own naming the character, so a tab or a non-breaking space is not
  reported as the space it looks like, and it is refused for a string field as well as a numeric
  one: a whitespace `local.path` was read as absent and sent the service to its managed checkout
  instead of the developer's directory.

- **A rejected key is named by its configuration key path, not by a file** ([#161]). Entries are
  validated across the whole configuration chain, so the key a message is about may have been
  contributed by appsettings, user secrets, an environment variable or the command line rather than
  by `servicesources.local.json` — a CI machine carrying a stale
  `ServiceSources__Services__orders__Local__Path` being the case that costs the most to find. Every
  message now ends with the key path and its environment spelling.

- **Managed checkouts no longer inherit the AppHost repository's MSBuild and NuGet settings**
  ([#119]). A checkout is cloned into `<AppHostDirectory>/.servicesources/checkouts/<service>/`,
  and MSBuild, NuGet, the .NET SDK host and analyzer configuration all find their settings by
  walking *up* — so another team's repository was built under rules written for yours. Central
  package management failed a checkout's restore with `NU1008`; a `packageSourceMapping` could
  silently confine it to the wrong feeds; an `.editorconfig` could raise its analyzers to errors;
  a `global.json` applied your SDK pin. `.servicesources/` now carries six tool-managed files that
  stop those walks, refreshed on upgrade. A checkout bringing its own keeps its own.

  **Read before upgrading:** package source mapping is now *off* inside checkouts, including
  mappings from your user- and machine-level `nuget.config`, because NuGet's `<clear />` discards
  everything accumulated above it. Set `SERVICESOURCES_KEEP_PACKAGE_SOURCE_MAPPING=1` to keep it
  enforced. The README documents each barrier and where its coverage stops.

- **The TypeScript AppHost sample no longer needs an unreleased Aspire CLI** ([#88]). The README put
  the floor for `samples/DemoAppHostTypeScript` at CLI **13.6.0**, which is not released. Nothing in
  the package changed — the requirement was stale. Measured against released **13.5.3**: the
  generated SDK type-checks clean under strict `tsc` and the sample runs end-to-end. Aspire's codegen
  omits the `*Promise`/`*PromiseImpl` wrapper pair for a bare Aspire interface return
  ([microsoft/aspire#19507]) — the six `TS2552` errors the README warned about — but emits it when
  the interface appears as an extension-method *receiver*, which the eight `[AspireExport]` shims
  added in `0.3.0` declare, so they carry it for `addService` too. The real floor is **13.5.3**, for
  an unrelated reason: an older CLI pins its generated host project below this package's 13.5.2
  Aspire floor and fails `aspire restore` with `NU1605`.

- **A misspelled `services` key in `servicesources.local.json` is named, rather than read as an
  empty file** ([#122]). Only the file's `services` subtree is read, so `{ "service": { ... } }`
  contributed nothing and the failure arrived as "no service sources are configured" — a description
  of an empty file, handed to a developer looking at a populated one. When nothing is configured
  anywhere and the file has no `services` key, a root key within two edits of `services` is now
  named:

  ```
  No service sources are configured: '/src/apphost/servicesources.local.json' has a top-level key
  'service'. Did you mean 'services'?
  ```

  Unrecognized root keys are still allowed — the file is entitled to carry keys of its own, and only
  `services` crosses into the AppHost's configuration. A root key differing from `services` only by
  case is read as the key itself, since configuration keys are case-insensitive.

### Documentation

- **Who builds a `"local"` checkout, and when** ([#81]). Aspire does, on every start: a `dotnet`
  service is launched with `dotnet run` from inside the checkout, so a cold clone compiles on
  first use and a checkout whose `ref` moved is recompiled rather than served from the previous
  ref's binaries. Measured, along with the two things to know when it goes wrong — the compiler's
  output goes to the resource's console in the dashboard rather than the AppHost's, and two `path`
  services sharing a `ProjectReference` inside one repository can collide over that project's
  build output. Nothing in the package changed.

## [0.3.1] - 2026-08-27

Publishes the two satellite packages, which `0.3.0` could not. Core `0.3.0` is on nuget.org
and is unchanged by this release in everything but its version number — there is no reason to
move a core-only AppHost off it.

### Fixed

- **`KoalaSoft.Aspire.Hosting.ServiceSources.Java` and `.JavaScript` are published again**
  ([#117]). Both satellites were rejected by nuget.org during the `0.3.0` release and exist at
  no version on that feed; `0.3.1` is the first release either of them reaches it at. The
  `0.3.0` core package published normally in the same run, so a `0.3.0` AppHost using only
  core is unaffected.

  The cause was the prerelease upper bound `0.3.0` introduced to stop a satellite pairing with a
  next-minor core ([#79]). nuget.org's gallery refuses one at push time — `The package manifest
  contains an invalid Version: '0.4.0-0'`, HTTP 400 — while the NuGet client, `dotnet pack`,
  `restore` and GitHub Packages all accept it ([NuGetGallery#6948], open), and `pack` emits only
  NU5104, a warning. The bound was correct on every surface the repository could observe and wrong
  on the one a release touches.

  It is now chosen per build: `[0.3.1, 0.4.0)` on a stable build for nuget.org,
  `[0.3.1-alpha.0.7, 0.4.0-0)` on a prerelease build for GitHub Packages. Nothing is lost — every
  prerelease of these packages goes to GitHub Packages, so nuget.org has no `0.4.0-*` for the
  plain bound to admit, and `0.3.0`'s pairing guarantee holds on both feeds.

### Changed

- CI packs the release shape as well as the prerelease one, and fails on a stable package whose
  nuspec declares a prerelease version anywhere ([#117]). Every pack before this ran off a tag
  and so was always a prerelease, which is why `0.3.0` passed every check and then failed the
  push. `RELEASING.md` records the rest of the process.

## [0.3.0] - 2026-08-27

### Breaking

- **Removed the public `ServiceResource` type** ([#62]). `AddService()` used to return a builder
  over a `ServiceResource` facade that was never added to `builder.Resources`. It now returns a
  builder over the resource Aspire actually runs — a `ProjectResource` for `local`, a container or
  executable resource for `container` and `kubernetes`, or whatever an `ILocalResourceKind`
  returns. The declared return type is unchanged, `IResourceBuilder<IResourceWithServiceDiscovery>`
  before and after, so call sites that only pass the result to `WithReference(...)` or
  `GetEndpoint(...)` keep compiling. What breaks is code that *names* the type:

  ```csharp
  // No longer compiles - the type is gone:
  ServiceResource resource = builder.AddService("orders").Resource;
  if (builder.AddService("orders").Resource is ServiceResource) { /* ... */ }
  ```

  An assembly compiled against `0.2.0` that references `ServiceResource` throws
  `TypeLoadException` at runtime against this version. Recompile it.

  To configure the resolved service, use the new `Configure<T>()`, or `As<T>()` when you
  need the concrete resource type:

  ```csharp
  builder.AddService("orders")
      .Configure<IResourceWithEnvironment>(r => r.WithReference(ordersDb))
      .Configure<IResourceWithWaitSupport>(r => r.WaitForCompletion(migrations));

  IResourceBuilder<ProjectResource> web = builder.AddService("web").As<ProjectResource>();
  ```

  `Configure<T>` is how you reach an extension constrained to a capability interface: calling
  `service.WithEnvironment(...)` directly fails with `CS0311`, before this release and after.

  See **Changed** below for two things that keep compiling and change behavior: calls on the
  returned builder that used to no-op, and the `kubernetes` resource rename.

- **A satellite package now accepts only core versions within its own minor** ([#79]).
  `KoalaSoft.Aspire.Hosting.ServiceSources.Java` and `.JavaScript` used to declare a floor on
  `KoalaSoft.Aspire.Hosting.ServiceSources`, so NuGet was free to satisfy a satellite with any
  later core, including one whose interfaces had moved:

  ```xml
  <!-- before: any core at or above this version -->
  <dependency id="KoalaSoft.Aspire.Hosting.ServiceSources" version="0.3.0" />
  <!-- after: this minor only -->
  <dependency id="KoalaSoft.Aspire.Hosting.ServiceSources" version="[0.3.0, 0.4.0-0)" />
  ```

  A satellite implements core's `ILocalResourceKind`, so a mismatched pair failed at run time with
  `MissingMethodException`/`TypeLoadException` rather than at restore. The minor is the boundary
  because that is where a breaking change ships below `1.0.0`; a core patch still resolves, so core
  can be serviced without republishing every satellite.

  If your AppHost references core and a satellite separately, moving core alone to the next minor
  now fails restore with `NU1107` rather than building and throwing at startup. Move both
  together, or drop the core reference and let the satellite bring core in for you — which is what
  the README's install section now recommends.

### Added

- `Configure<T>()` and `As<T>()`, for configuring the resource a service resolved to from
  the AppHost that called `AddService()` ([#62], fixes [#53]). `Configure<T>` is skipped
  with a logged warning for the `url` and `kubernetes` sources, which run out of band;
  `As<T>` throws for them.
- A `kind` extension point for the `local` source: `ILocalResourceKind` and
  `AddLocalKind(...)` let a satellite package teach `local` to run a non-.NET service
  ([#55], closes [#41]).
- A `javascript` kind for the `local` source, in the satellite package
  `KoalaSoft.Aspire.Hosting.ServiceSources.JavaScript` ([#59], closes [#44]). After
  `builder.UseJavaScript()`, a `local` service with `kind: javascript` is cloned like any other
  and run through `Aspire.Hosting.JavaScript`. Its `javascript:` block picks the integration —
  `javascript`, `vite`, `nextjs`, `node` or `bun` — plus the package manager, the app directory,
  and the HTTP endpoint a consumer's `WithReference(...)` resolves against.
- A `java` kind for the `local` source, in the satellite package
  `KoalaSoft.Aspire.Hosting.ServiceSources.Java` ([#60], closes [#45]). After
  `builder.UseJava()`, a `local` service with `kind: java` runs through the Aspire Community
  Toolkit's Java integration. Its `java:` block selects exactly one run mode — a Maven goal, a
  Gradle task, or a pre-built jar — and `mavenGoal`/`gradleTask` run the repository's own
  `mvnw`/`gradlew`, so a JDK is required but Maven or Gradle itself is not.
- Authentication for private git repositories, resolved through the developer's existing
  git credential helpers ([#56]).
- `AddService()` is exported to Aspire's Type System, so TypeScript AppHosts can call
  `builder.addService('orders')` ([#51]).
- Port bounds validation (1-65535) for the `kubernetes` source, matching the check the
  `container` source already had ([#40], fixes [#23]).

### Changed

- **The Java satellite accepts older Community Toolkit versions** ([#80]). Its floor was the
  version it happened to be developed against rather than the oldest carrying the API it
  calls, so consumers already on 13.3.0 were excluded for no reason. `WithMavenGoal`,
  `WithGradleTask` and `WithWrapperPath` all first ship in
  `CommunityToolkit.Aspire.Hosting.Java` **13.3.0**, so the floor moves from 13.4.0 to that.

  Nothing changes for consumers on a newer version: NuGet takes the lowest version satisfying
  every constraint, so a floor only decides how far *back* a consumer may go. The JavaScript
  satellite's floor was left alone here, since it moves in step with core's `Aspire.Hosting` —
  see **The Aspire floor moves from 13.4.6 to 13.5.2** ([#112]) below.

- **Calls on an `AddService()` result that used to do nothing now take effect** ([#62]).
  `IResourceWithServiceDiscovery` extends `IResourceWithEndpoints` and `IResource`, so every
  Aspire extension constrained to those already compiled against `AddService()`'s return type:

  ```csharp
  IResourceBuilder<IResourceWithServiceDiscovery> service = builder.AddService("orders");

  service.WithHttpEndpoint(targetPort: 1234);   // compiles - before and after
  service.WithExplicitStart();
  service.ExcludeFromManifest();
  service.WithAnnotation(annotation);
  ```

  Against the old facade these silently did nothing, because it was never in
  `builder.Resources`; they now land on the real, registered resource. Nothing stops compiling,
  so an AppHost carrying one changes behavior on upgrade with no diagnostic — re-read any such
  call as live rather than inert.
- **`kubernetes`-sourced resources are renamed from `{service}-portforward` to `{service}`**
  ([#62]). Aspire keys service discovery off the resource name, so the old name published the
  endpoint as `services__orders-portforward__…` and a consumer resolving `orders` never found
  it. The name is user-visible, though: it is what the dashboard shows, so anything keying off
  it — a `WithReference` by string, saved dashboard state, external log or trace queries
  filtering on resource name — sees a rename.
- Developer-config fields that a service's source does not use — `port` under a `local`
  source, `context` under a `container` source — now fail fast with a
  `ServiceSourcesConfigurationException` naming every offending field, instead of being
  silently ignored ([#43], fixes [#24]).
- `local` services resolve eagerly during `AddService()` rather than at `BeforeStartEvent`,
  because a real resource has to exist by the time `AddService()` returns ([#62]). Wall-clock is
  unchanged — the first `AddService()` prefetches every `local` service in the catalog in
  parallel. But a checkout failure now throws from the failing `AddService()` rather than being
  aggregated, and `AddLocalKind(...)` must be called before the first `AddService()`.
- Superseded preview packages are pruned from the GitHub Packages feed after each release,
  keeping the five most recent ([#68]).
- **The Aspire floor moves from 13.4.6 to 13.5.2** ([#112], fixes [#89]). `Aspire.Hosting` and
  `Aspire.Hosting.JavaScript` move together as one matched set, because the latter at 13.4.6 is
  the half that breaks once `Aspire.Hosting` reaches 13.5.x.

  **Move your AppHost's own Aspire version with it.** In an AppHost still on 13.4.x this lifts
  `Aspire.Hosting` alone, leaving `Aspire.AppHost.Sdk`, `Aspire.Hosting.AppHost` and the DCP and
  dashboard packages behind — a mixed Aspire family that restore reports nothing about. Raise
  `Aspire.AppHost.Sdk` and `Aspire.Hosting.AppHost` to 13.5.2 or later at the same time.

### Fixed

- **The published packages now carry the `polyglot` NuGet tag** ([#112]). It is what `aspire add`
  reads to surface a package to non-C# AppHosts — the audience this release's Type System exports
  exist for. Aspire's own targets append it only in the per-framework inner builds, while `pack`
  generates the nuspec from the cross-targeting outer pass, so all three packages packed without
  it. Appended in `Directory.Build.targets` instead, under Aspire's own condition so the two
  cannot both add it.

- **A `kind: javascript` service no longer throws `MethodAccessException` when Aspire resolves
  above the JavaScript integration** ([#112], fixes [#89]). An AppHost on Aspire 13.5.x pulled
  `Aspire.Hosting` up with it while nothing lifted `Aspire.Hosting.JavaScript` above the floor
  this package declared. 13.4.6 of it reaches into `Aspire.Hosting` internals across a
  friend-assembly boundary that 13.5.x revokes, so the pair restored and compiled clean and then
  threw the first time a `javascript` service resolved. Raising the floor settles it, and from
  Aspire 13.5.0 on `Aspire.Hosting.JavaScript` references no `Aspire.Hosting` internals at all.
  The Java satellite was never affected.

- A service consumed by a *container* now works for every source except `url` ([#62], fixes
  [#58]). The resource returned by `AddService()` is registered with the app model, so DCP
  creates the Service object a container-to-container reference needs. For `url`, a
  `BeforeStartEvent` pre-flight now reports the unsupported combination clearly instead of
  letting DCP fail with `Host endpoint ... should have an associated DCP Service resource`;
  lifting that limitation is tracked as [#72].

### Documentation

- nuget.org version and download badges, and a Preview builds section explaining that the
  GitHub Packages feed needs a `read:packages` token ([#67]).
- How to run several services out of one repository ([#64]).
- The install section now says to add a satellite package *instead of* the core package
  rather than alongside it, so an AppHost that uses one carries a single reference and has no
  second version to keep in step ([#79]).
- The guest-language section and the TypeScript sample now name the Aspire CLI version they
  need, 13.6.0 or newer - the codegen fix they depend on is in no released CLI yet ([#57]).

## [0.2.0] - 2026-08-18

### Added

- `net8.0` and `net9.0` targets alongside `net10.0` ([#39]).
- README documentation for the `url` and `container` sources, and a sample AppHost that
  exercises every source ([#39]).
- NuGet discoverability tags on the package ([#38]).

## [0.1.0] - 2026-08-18

Initial release, published to nuget.org as `KoalaSoft.Aspire.Hosting.ServiceSources`.
Targets `net10.0`.

### Added

- `builder.AddService("name")`, resolving a service from a `servicesources.yaml` catalog
  plus a per-developer `servicesources.local.json` override, so where a service comes from
  is a developer's choice rather than something baked into the AppHost.
- Four sources: `local` (a managed git checkout, or a self-managed working copy via
  `path`), `kubernetes` (a `kubectl port-forward` against a dev cluster), `url` (a fixed,
  already-known URL), and `container` (a published image run locally).
- Git checkout management over LibGit2Sharp: clone, fetch-and-retry for a ref that is not
  resolvable locally, and a guard against discarding uncommitted changes in a checkout.
- Local checkouts keyed per service under the AppHost directory, resolved in parallel at
  `BeforeStartEvent`.
- Fail-fast configuration validation with `ServiceSourcesConfigurationException`.
- MIT license, README, symbol packages, and Trusted Publishing (OIDC) to nuget.org.

[Unreleased]: https://github.com/flojon/aspire-servicesources/compare/v0.8.0...HEAD
[0.8.0]: https://github.com/flojon/aspire-servicesources/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/flojon/aspire-servicesources/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/flojon/aspire-servicesources/compare/v0.5.1...v0.6.0
[0.5.1]: https://github.com/flojon/aspire-servicesources/compare/v0.4.1...v0.5.1
[0.4.1]: https://github.com/flojon/aspire-servicesources/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/flojon/aspire-servicesources/compare/v0.3.1...v0.4.0
[0.3.1]: https://github.com/flojon/aspire-servicesources/compare/v0.3.0...v0.3.1
[0.3.0]: https://github.com/flojon/aspire-servicesources/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/flojon/aspire-servicesources/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/flojon/aspire-servicesources/releases/tag/v0.1.0

[#2]: https://github.com/flojon/aspire-servicesources/issues/2
[#23]: https://github.com/flojon/aspire-servicesources/issues/23
[#24]: https://github.com/flojon/aspire-servicesources/issues/24
[#38]: https://github.com/flojon/aspire-servicesources/pull/38
[#39]: https://github.com/flojon/aspire-servicesources/pull/39
[#40]: https://github.com/flojon/aspire-servicesources/pull/40
[#41]: https://github.com/flojon/aspire-servicesources/issues/41
[#43]: https://github.com/flojon/aspire-servicesources/pull/43
[#44]: https://github.com/flojon/aspire-servicesources/issues/44
[#45]: https://github.com/flojon/aspire-servicesources/issues/45
[#51]: https://github.com/flojon/aspire-servicesources/pull/51
[#53]: https://github.com/flojon/aspire-servicesources/issues/53
[#55]: https://github.com/flojon/aspire-servicesources/pull/55
[#56]: https://github.com/flojon/aspire-servicesources/pull/56
[#57]: https://github.com/flojon/aspire-servicesources/pull/57
[#58]: https://github.com/flojon/aspire-servicesources/issues/58
[#59]: https://github.com/flojon/aspire-servicesources/pull/59
[#60]: https://github.com/flojon/aspire-servicesources/pull/60
[#62]: https://github.com/flojon/aspire-servicesources/pull/62
[#63]: https://github.com/flojon/aspire-servicesources/issues/63
[#64]: https://github.com/flojon/aspire-servicesources/pull/64
[#66]: https://github.com/flojon/aspire-servicesources/issues/66
[#67]: https://github.com/flojon/aspire-servicesources/pull/67
[#68]: https://github.com/flojon/aspire-servicesources/pull/68
[#69]: https://github.com/flojon/aspire-servicesources/issues/69
[#72]: https://github.com/flojon/aspire-servicesources/issues/72
[#76]: https://github.com/flojon/aspire-servicesources/issues/76
[#79]: https://github.com/flojon/aspire-servicesources/issues/79
[#80]: https://github.com/flojon/aspire-servicesources/issues/80
[#81]: https://github.com/flojon/aspire-servicesources/issues/81
[#85]: https://github.com/flojon/aspire-servicesources/issues/85
[#88]: https://github.com/flojon/aspire-servicesources/issues/88
[#89]: https://github.com/flojon/aspire-servicesources/issues/89
[#112]: https://github.com/flojon/aspire-servicesources/pull/112
[#117]: https://github.com/flojon/aspire-servicesources/pull/117
[#118]: https://github.com/flojon/aspire-servicesources/issues/118
[#119]: https://github.com/flojon/aspire-servicesources/issues/119
[#122]: https://github.com/flojon/aspire-servicesources/issues/122
[#124]: https://github.com/flojon/aspire-servicesources/issues/124
[#125]: https://github.com/flojon/aspire-servicesources/issues/125
[#128]: https://github.com/flojon/aspire-servicesources/pull/128
[#130]: https://github.com/flojon/aspire-servicesources/issues/130
[#131]: https://github.com/flojon/aspire-servicesources/issues/131
[#133]: https://github.com/flojon/aspire-servicesources/issues/133
[#134]: https://github.com/flojon/aspire-servicesources/issues/134
[#144]: https://github.com/flojon/aspire-servicesources/issues/144
[#150]: https://github.com/flojon/aspire-servicesources/issues/150
[#158]: https://github.com/flojon/aspire-servicesources/issues/158
[#159]: https://github.com/flojon/aspire-servicesources/issues/159
[#160]: https://github.com/flojon/aspire-servicesources/issues/160
[#161]: https://github.com/flojon/aspire-servicesources/issues/161
[#167]: https://github.com/flojon/aspire-servicesources/issues/167
[#170]: https://github.com/flojon/aspire-servicesources/issues/170
[#171]: https://github.com/flojon/aspire-servicesources/issues/171
[#180]: https://github.com/flojon/aspire-servicesources/pull/180
[#182]: https://github.com/flojon/aspire-servicesources/issues/182
[#187]: https://github.com/flojon/aspire-servicesources/issues/187
[#200]: https://github.com/flojon/aspire-servicesources/issues/200
[#206]: https://github.com/flojon/aspire-servicesources/issues/206
[#207]: https://github.com/flojon/aspire-servicesources/issues/207
[#208]: https://github.com/flojon/aspire-servicesources/issues/208
[#209]: https://github.com/flojon/aspire-servicesources/issues/209
[#214]: https://github.com/flojon/aspire-servicesources/issues/214
[#215]: https://github.com/flojon/aspire-servicesources/issues/215
[#216]: https://github.com/flojon/aspire-servicesources/issues/216
[#217]: https://github.com/flojon/aspire-servicesources/issues/217
[#220]: https://github.com/flojon/aspire-servicesources/issues/220
[#222]: https://github.com/flojon/aspire-servicesources/issues/222
[#223]: https://github.com/flojon/aspire-servicesources/issues/223
[#224]: https://github.com/flojon/aspire-servicesources/issues/224
[#225]: https://github.com/flojon/aspire-servicesources/issues/225
[#233]: https://github.com/flojon/aspire-servicesources/issues/233
[#235]: https://github.com/flojon/aspire-servicesources/issues/235
[#236]: https://github.com/flojon/aspire-servicesources/issues/236
[#241]: https://github.com/flojon/aspire-servicesources/issues/241
[#247]: https://github.com/flojon/aspire-servicesources/issues/247
[#258]: https://github.com/flojon/aspire-servicesources/issues/258
[#271]: https://github.com/flojon/aspire-servicesources/issues/271
[#279]: https://github.com/flojon/aspire-servicesources/issues/279
[#291]: https://github.com/flojon/aspire-servicesources/issues/291
[#313]: https://github.com/flojon/aspire-servicesources/issues/313
[#314]: https://github.com/flojon/aspire-servicesources/issues/314
[#317]: https://github.com/flojon/aspire-servicesources/issues/317
[#318]: https://github.com/flojon/aspire-servicesources/issues/318
[#345]: https://github.com/flojon/aspire-servicesources/issues/345
[#350]: https://github.com/flojon/aspire-servicesources/issues/350
[#359]: https://github.com/flojon/aspire-servicesources/issues/359
[#362]: https://github.com/flojon/aspire-servicesources/issues/362
[#372]: https://github.com/flojon/aspire-servicesources/issues/372
[#375]: https://github.com/flojon/aspire-servicesources/issues/375
[#378]: https://github.com/flojon/aspire-servicesources/issues/378
[#385]: https://github.com/flojon/aspire-servicesources/issues/385
[#415]: https://github.com/flojon/aspire-servicesources/issues/415
[#416]: https://github.com/flojon/aspire-servicesources/issues/416
[#448]: https://github.com/flojon/aspire-servicesources/issues/448
[#449]: https://github.com/flojon/aspire-servicesources/issues/449
[#462]: https://github.com/flojon/aspire-servicesources/issues/462
[#463]: https://github.com/flojon/aspire-servicesources/issues/463
[#473]: https://github.com/flojon/aspire-servicesources/issues/473
[#474]: https://github.com/flojon/aspire-servicesources/issues/474
[#480]: https://github.com/flojon/aspire-servicesources/issues/480

[microsoft/aspire#19507]: https://github.com/microsoft/aspire/issues/19507
[NuGetGallery#6948]: https://github.com/NuGet/NuGetGallery/issues/6948
[#397]: https://github.com/flojon/aspire-servicesources/issues/397
[#398]: https://github.com/flojon/aspire-servicesources/issues/398
[#399]: https://github.com/flojon/aspire-servicesources/issues/399
[#298]: https://github.com/flojon/aspire-servicesources/issues/298
[#481]: https://github.com/flojon/aspire-servicesources/issues/481
[#490]: https://github.com/flojon/aspire-servicesources/issues/490
[#486]: https://github.com/flojon/aspire-servicesources/issues/486
[#499]: https://github.com/flojon/aspire-servicesources/issues/499
[#479]: https://github.com/flojon/aspire-servicesources/issues/479
[#433]: https://github.com/flojon/aspire-servicesources/issues/433
[#446]: https://github.com/flojon/aspire-servicesources/issues/446
[#475]: https://github.com/flojon/aspire-servicesources/issues/475
