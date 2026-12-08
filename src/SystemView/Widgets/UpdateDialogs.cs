using SystemView.Core;
using SystemView.Core.Discovery;
using SystemView.Core.Updater;
using static SystemView.Core.I18n.I18n;

namespace SystemView.Widgets;

public static class UpdateDialogs
{
    public static void InstallCss()
    {
        var display = Gdk.Display.GetDefault();
        if (display is null)
        {
            return;
        }

        var provider = Gtk.CssProvider.New();
        provider.LoadFromString(
            ".update-notes-view {\n" +
            "  font-family: monospace;\n" +
            "  font-size: 0.9em;\n" +
            "  padding: 10px;\n" +
            "  border-radius: 8px;\n" +
            "  background-color: alpha(currentColor, 0.05);\n" +
            "}\n" +
            ".update-error-card {\n" +
            "  padding: 10px 14px;\n" +
            "  border-radius: 8px;\n" +
            "  background-color: alpha(@error_color, 0.12);\n" +
            "  border: 1px solid alpha(@error_color, 0.35);\n" +
            "}\n");
        Gtk.StyleContext.AddProviderForDisplay(display, provider, Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
    }

    public static void PresentAboutDialog(Gtk.Window parent)
    {
        var dialog = Adw.AboutDialog.New();
        dialog.SetApplicationName("System View");
        dialog.SetApplicationIcon(Metadata.AppId);
        dialog.SetVersion(Metadata.Version);
        dialog.SetDeveloperName(Metadata.Author);
        dialog.SetDevelopers([$"{Metadata.Author} <{Metadata.AuthorEmail}>"]);
        dialog.SetWebsite($"https://github.com/{Metadata.GitHubRepo}");
        dialog.SetIssueUrl($"https://github.com/{Metadata.GitHubRepo}/issues");
        dialog.SetComments(Translate("Your system and hardware at a glance."));
        dialog.SetLicenseType(Gtk.License.MitX11);
        dialog.SetCopyright($"© 2026 {Metadata.Author}");
        dialog.Present(parent);
    }

    public static void PresentOptionalToolsDialog(Gtk.Window parent, LinuxFiles files, IReadOnlyList<string> missingTools)
    {
        var lines = missingTools.Select(tool =>
        {
            var explanation = tool switch
            {
                "glxinfo" => Translate("OpenGL information"),
                "vulkaninfo" => Translate("Vulkan information"),
                "pactl" => Translate("Audio server and default devices"),
                "timeout" => Translate("Bounded background queries"),
                "dmidecode" or "pkexec" => Translate("Additional processor and memory details"),
                "libcups" => Translate("Printer information"),
                _ => tool,
            };
            return $"{tool} — {explanation}";
        });

        var dialog = Adw.AlertDialog.New(Translate("Optional software"), null);
        var content = Gtk.Box.New(Gtk.Orientation.Vertical, 12);

        var details = Gtk.Label.New(string.Join("\n", lines));
        details.SetSelectable(true);
        details.SetWrap(true);
        details.SetXalign(0.0f);
        content.Append(details);

        if (files.Sandboxed)
        {
            var note = Gtk.Label.New(Translate("The Flatpak can only use software available inside its sandbox."));
            note.SetWrap(true);
            note.SetXalign(0.0f);
            content.Append(note);
        }
        else if (OptionalTools.NixOsPackages(files, missingTools) is { } nixPackages)
        {
            if (nixPackages.Count > 0)
            {
                var label = Gtk.Label.New(Translate("Add these packages to environment.systemPackages in your NixOS configuration:"));
                label.SetXalign(0.0f);
                label.SetWrap(true);
                label.AddCssClass("heading");
                content.Append(label);

                var text = Gtk.Label.New($"[ {string.Join(" ", nixPackages.Select(n => $"pkgs.{n}"))} ]");
                text.SetXalign(0.0f);
                text.SetSelectable(true);
                text.SetWrap(true);
                text.AddCssClass("monospace");
                content.Append(text);

                var note = Gtk.Label.New(Translate("Apply your configuration with sudo nixos-rebuild switch."));
                note.SetXalign(0.0f);
                note.SetWrap(true);
                note.SetSelectable(true);
                content.Append(note);
            }

            if (missingTools.Contains("pkexec"))
            {
                var note = Gtk.Label.New(Translate("Enable security.polkit.enable and a graphical authentication agent for additional hardware details."));
                note.SetXalign(0.0f);
                note.SetWrap(true);
                note.SetSelectable(true);
                content.Append(note);
            }

            if (missingTools.Contains("libcups"))
            {
                var note = Gtk.Label.New(Translate("The CUPS library must also be available to the application at runtime."));
                note.SetXalign(0.0f);
                note.SetWrap(true);
                content.Append(note);
            }
        }
        else if (OptionalTools.InstallCommand(files, missingTools) is { } command)
        {
            var label = Gtk.Label.New(Translate("Install using your package manager:"));
            label.SetXalign(0.0f);
            label.SetWrap(true);
            label.AddCssClass("heading");
            content.Append(label);

            var text = Gtk.Label.New(command);
            text.SetXalign(0.0f);
            text.SetSelectable(true);
            text.SetWrap(true);
            text.AddCssClass("monospace");
            content.Append(text);
        }
        else
        {
            var note = Gtk.Label.New(Translate("Install the missing software using your package manager."));
            note.SetWrap(true);
            note.SetXalign(0.0f);
            content.Append(note);
        }

        dialog.SetExtraChild(content);
        dialog.AddResponse("close", Translate("Close"));
        dialog.SetCloseResponse("close");
        dialog.Present(parent);
    }

    public static void PresentUpdateDialog(
        Gtk.Window parent,
        UpdateCheckResult result,
        Func<bool> isWindowClosed,
        Func<UpdateReleaseInfo, string, CancellationToken, Action<UpdateProgress>, string> updateInstaller,
        Func<string, bool> appRelauncher,
        Action<CancellationTokenSource?> setInstallCts,
        Action onInstalled,
        Action<string> showToast)
    {
        var rel = result.Release;
        if (rel is null)
        {
            return;
        }

        var dialog = Adw.Dialog.New();
        dialog.SetTitle(Translate("Update Available"));
        dialog.SetContentWidth(500);
        dialog.SetContentHeight(440);

        var toolbar = Adw.ToolbarView.New();
        var header = Adw.HeaderBar.New();
        toolbar.AddTopBar(header);

        var body = Gtk.Box.New(Gtk.Orientation.Vertical, 14);
        body.SetMarginTop(12);
        body.SetMarginBottom(18);
        body.SetMarginStart(18);
        body.SetMarginEnd(18);

        var infoGroup = Adw.PreferencesGroup.New();
        var verRow = Adw.ActionRow.New();
        verRow.SetUseMarkup(false);
        verRow.SetTitle(Translate("New Version"));
        verRow.SetSubtitle($"{result.CurrentVersion} → {rel.Version}");
        infoGroup.Add(verRow);

        if (result.CanSelfUpdate && !string.IsNullOrEmpty(rel.AssetName))
        {
            var pkgRow = Adw.ActionRow.New();
            pkgRow.SetUseMarkup(false);
            pkgRow.SetTitle(Translate("Package"));
            pkgRow.SetSubtitle(rel.AssetSize > 0 ? $"{rel.AssetName} ({Updater.FormatBytes(rel.AssetSize)})" : rel.AssetName);
            infoGroup.Add(pkgRow);
        }

        body.Append(infoGroup);

        if (!string.IsNullOrEmpty(rel.Notes))
        {
            var notesHeading = Gtk.Label.New(Translate("What's New"));
            notesHeading.SetHalign(Gtk.Align.Start);
            notesHeading.AddCssClass("heading");
            body.Append(notesHeading);

            var notesScroll = Gtk.ScrolledWindow.New();
            notesScroll.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
            notesScroll.SetVexpand(true);
            notesScroll.SetMinContentHeight(130);

            var notesView = Gtk.TextView.New();
            notesView.SetEditable(false);
            notesView.SetCursorVisible(false);
            notesView.SetWrapMode(Gtk.WrapMode.WordChar);
            notesView.AddCssClass("update-notes-view");
            notesView.GetBuffer().SetText(rel.Notes, -1);
            notesScroll.SetChild(notesView);
            body.Append(notesScroll);
        }

        var progressBox = Gtk.Box.New(Gtk.Orientation.Vertical, 6);
        progressBox.SetVisible(false);

        var statusLbl = Gtk.Label.New(string.Empty);
        statusLbl.SetName("update-status-label");
        statusLbl.SetHalign(Gtk.Align.Start);
        statusLbl.SetWrap(true);
        statusLbl.AddCssClass("dim-label");
        progressBox.Append(statusLbl);

        var progressBar = Gtk.ProgressBar.New();
        progressBar.SetName("update-progress-bar");
        progressBar.SetShowText(true);
        progressBox.Append(progressBar);
        body.Append(progressBox);

        var errCard = Gtk.Box.New(Gtk.Orientation.Vertical, 4);
        errCard.SetName("update-error-card");
        errCard.AddCssClass("update-error-card");
        errCard.SetVisible(false);

        var errLbl = Gtk.Label.New(string.Empty);
        errLbl.SetHalign(Gtk.Align.Start);
        errLbl.SetWrap(true);
        errLbl.SetSelectable(true);
        errCard.Append(errLbl);
        body.Append(errCard);

        var btnBox = Gtk.Box.New(Gtk.Orientation.Horizontal, 10);
        btnBox.SetHalign(Gtk.Align.End);
        btnBox.SetMarginTop(4);

        if (result.CanSelfUpdate && !string.IsNullOrEmpty(result.AppImagePath))
        {
            var resolvedAppImage = result.AppImagePath;
            var updating = false;
            string? updatedPath = null;
            CancellationTokenSource? activeCts = null;

            var cancelBtn = Gtk.Button.NewWithLabel(Translate("Later"));
            cancelBtn.SetName("update-cancel-button");
            cancelBtn.AddCssClass("pill");

            var installBtn = Gtk.Button.NewWithLabel(Translate("Download & Install"));
            installBtn.SetName("update-install-button");
            installBtn.AddCssClass("suggested-action");
            installBtn.AddCssClass("pill");

            var restartBtn = Gtk.Button.NewWithLabel(Translate("Restart Now"));
            restartBtn.SetName("update-restart-button");
            restartBtn.AddCssClass("suggested-action");
            restartBtn.AddCssClass("pill");
            restartBtn.SetVisible(false);

            cancelBtn.OnClicked += (_, _) =>
            {
                if (updating)
                {
                    activeCts?.Cancel();
                    statusLbl.SetText(Translate("Cancelling update…"));
                    cancelBtn.SetSensitive(false);
                }
                else
                {
                    dialog.Close();
                }
            };

            restartBtn.OnClicked += (_, _) =>
            {
                var pathToLaunch = updatedPath ?? resolvedAppImage;
                dialog.Close();
                appRelauncher(pathToLaunch);
                parent.Close();
            };

            installBtn.OnClicked += (_, _) =>
            {
                if (updating)
                {
                    return;
                }

                updating = true;
                dialog.SetCanClose(false);
                errCard.SetVisible(false);
                progressBox.SetVisible(true);
                progressBar.SetFraction(0.0);
                progressBar.SetText("0%");
                statusLbl.SetText(Translate("Downloading update…"));
                installBtn.SetSensitive(false);
                cancelBtn.SetLabel(Translate("Cancel"));

                var cts = new CancellationTokenSource();
                activeCts = cts;
                setInstallCts(cts);

                Task.Run(() =>
                {
                    string? pathResult = null;
                    Exception? errorResult = null;
                    try
                    {
                        pathResult = updateInstaller(rel, resolvedAppImage, cts.Token, prog =>
                        {
                            GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
                            {
                                if (isWindowClosed())
                                {
                                    return false;
                                }

                                var frac = Math.Clamp(prog.Fraction, 0.0, 1.0);
                                progressBar.SetFraction(frac);
                                progressBar.SetText($"{Math.Round(frac * 100.0):0}%");
                                statusLbl.SetText(prog.Stage switch
                                {
                                    "downloading" => Translate("Downloading update…"),
                                    "verifying" => Translate("Verifying SHA-256 checksum…"),
                                    "installing" => Translate("Installing update…"),
                                    _ => prog.Detail,
                                });
                                return false;
                            });
                        });
                    }
                    catch (Exception ex)
                    {
                        errorResult = ex;
                    }

                    GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
                    {
                        if (isWindowClosed())
                        {
                            cts.Dispose();
                            return false;
                        }

                        updating = false;
                        dialog.SetCanClose(true);
                        setInstallCts(null);
                        activeCts = null;
                        cancelBtn.SetSensitive(true);
                        cancelBtn.SetLabel(Translate("Later"));

                        if (pathResult is not null)
                        {
                            updatedPath = pathResult;
                            onInstalled();
                            progressBar.SetFraction(1.0);
                            progressBar.SetText("100%");
                            statusLbl.SetText(Translate("Update installed. Restart System View to use version %{version}.", ("version", rel.Version)));
                            installBtn.SetVisible(false);
                            restartBtn.SetVisible(true);
                        }
                        else if (cts.IsCancellationRequested)
                        {
                            progressBox.SetVisible(false);
                            installBtn.SetSensitive(true);
                        }
                        else
                        {
                            progressBox.SetVisible(false);
                            errLbl.SetText(errorResult?.Message ?? Translate("Update failed."));
                            errCard.SetVisible(true);
                            installBtn.SetSensitive(true);
                        }

                        cts.Dispose();
                        return false;
                    });
                });
            };

            btnBox.Append(cancelBtn);
            btnBox.Append(installBtn);
            btnBox.Append(restartBtn);
        }
        else
        {
            var hintLbl = Gtk.Label.New(Translate("In-app updates are only available for the AppImage package."));
            hintLbl.SetHalign(Gtk.Align.Start);
            hintLbl.SetWrap(true);
            hintLbl.AddCssClass("dim-label");
            body.Append(hintLbl);

            var closeBtn = Gtk.Button.NewWithLabel(Translate("Close"));
            closeBtn.AddCssClass("pill");
            closeBtn.OnClicked += (_, _) => dialog.Close();

            var openBtn = Gtk.Button.NewWithLabel(Translate("Open Release Page"));
            openBtn.SetName("update-open-release-button");
            openBtn.AddCssClass("suggested-action");
            openBtn.AddCssClass("pill");
            openBtn.OnClicked += (_, _) =>
            {
                OpenReleaseUri(parent, rel.ReleaseUrl, showToast);
                dialog.Close();
            };

            btnBox.Append(closeBtn);
            btnBox.Append(openBtn);
        }

        body.Append(btnBox);
        toolbar.SetContent(body);
        dialog.SetChild(toolbar);
        dialog.Present(parent);
    }

    private static async void OpenReleaseUri(Gtk.Window parent, string url, Action<string> showToast)
    {
        try
        {
            var launcher = Gtk.UriLauncher.New(url);
            await launcher.LaunchAsync(parent);
        }
        catch
        {
            showToast(Translate("Could not open release page."));
        }
    }
}
