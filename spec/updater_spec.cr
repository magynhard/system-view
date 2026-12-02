require "spec"
require "file_utils"
require "../src/updater"

private def with_temp_dir(&)
  dir = File.join(Dir.tempdir, "system-view-updater-spec-#{Process.pid}-#{Random.rand(100_000)}")
  Dir.mkdir_p(dir)
  begin
    yield dir
  ensure
    FileUtils.rm_rf(dir) if Dir.exists?(dir)
  end
end

describe SystemView::Updater do
  it "compares semantic versions accurately" do
    SystemView::Updater.version_newer?("0.4.6", "0.4.5").should be_true
    SystemView::Updater.version_newer?("v0.5.0", "0.4.9").should be_true
    SystemView::Updater.version_newer?("0.10.0", "0.9.9").should be_true
    SystemView::Updater.version_newer?("1.0.0", "0.9.9").should be_true
    SystemView::Updater.version_newer?("0.4.5", "0.4.5").should be_false
    SystemView::Updater.version_newer?("0.4.4", "0.4.5").should be_false
    SystemView::Updater.version_newer?("0.4.5-rc1", "0.4.5").should be_false
    SystemView::Updater.version_newer?("0.4.5", "0.4.5-rc1").should be_true
  end

  it "enforces the 24-hour daily update check cooldown" do
    now = Time.utc(2026, 12, 2, 12, 0, 0)
    SystemView::Updater.check_due?(nil, now).should be_true
    SystemView::Updater.check_due?("", now).should be_true
    SystemView::Updater.check_due?("invalid-ts", now).should be_true
    SystemView::Updater.check_due?((now - 23.hours).to_rfc3339, now).should be_false
    SystemView::Updater.check_due?((now - 24.hours).to_rfc3339, now).should be_true
    SystemView::Updater.check_due?((now - 25.hours).to_rfc3339, now).should be_true
  end

  it "validates GitHub HTTPS download URLs strictly" do
    SystemView::Updater.allowed_download_url?("https://github.com/magynhard/system-view.cr/releases/download/0.4.6/System_View-0.4.6-x86_64.AppImage").should be_true
    SystemView::Updater.allowed_download_url?("https://objects.githubusercontent.com/github-production-release-asset/foo").should be_true
    SystemView::Updater.allowed_download_url?("http://github.com/magynhard/system-view.cr/releases/download/0.4.6/a.AppImage").should be_false
    SystemView::Updater.allowed_download_url?("https://evil.example.com/a.AppImage").should be_false
  end

  it "parses GitHub release JSON, skips drafts/prereleases, and selects matching AppImage + SHA-256 assets" do
    json = <<-JSON
    {
      "tag_name": "0.4.6",
      "draft": false,
      "prerelease": false,
      "html_url": "https://github.com/magynhard/system-view.cr/releases/tag/0.4.6",
      "body": "- Added in-app AppImage updater\\n- Flatpak software center shortcut",
      "assets": [
        {
          "name": "System_View-0.4.6-x86_64.AppImage",
          "size": 36000000,
          "browser_download_url": "https://github.com/magynhard/system-view.cr/releases/download/0.4.6/System_View-0.4.6-x86_64.AppImage"
        },
        {
          "name": "System_View-0.4.6-x86_64.AppImage.sha256",
          "size": 100,
          "browser_download_url": "https://github.com/magynhard/system-view.cr/releases/download/0.4.6/System_View-0.4.6-x86_64.AppImage.sha256"
        },
        {
          "name": "System_View-0.4.6-x86_64.flatpak",
          "size": 1800000,
          "browser_download_url": "https://github.com/magynhard/system-view.cr/releases/download/0.4.6/System_View-0.4.6-x86_64.flatpak"
        }
      ]
    }
    JSON

    rel = SystemView::Updater.parse_github_release(json, arch: "x86_64").not_nil!
    rel.version.should eq("0.4.6")
    rel.tag_name.should eq("0.4.6")
    rel.asset_name.should eq("System_View-0.4.6-x86_64.AppImage")
    rel.can_self_update?.should be_true
    rel.asset_size.should eq(36_000_000_u64)
    rel.notes.should contain("Added in-app AppImage updater")

    arm_rel = SystemView::Updater.parse_github_release(json, arch: "aarch64").not_nil!
    arm_rel.can_self_update?.should be_false

    pre_json = json.sub("\"prerelease\": false", "\"prerelease\": true")
    SystemView::Updater.parse_github_release(pre_json, arch: "x86_64").should be_nil
  end

  it "detects runtime kind and host software center in Flatpak mode" do
    with_temp_dir do |dir|
      fake_appimage = File.join(dir, "System_View-0.4.5-x86_64.AppImage")
      File.write(fake_appimage, "appimage-v1")

      SystemView::Updater.detect_runtime(appimage_env: fake_appimage, sandboxed: false).should eq(SystemView::RuntimeKind::AppImage)
      SystemView::Updater.detect_runtime(appimage_env: nil, sandboxed: false).should eq(SystemView::RuntimeKind::Native)
      SystemView::Updater.detect_runtime(appimage_env: fake_appimage, sandboxed: true).should eq(SystemView::RuntimeKind::Flatpak)

      fake_host = File.join(dir, "host-root")
      Dir.mkdir_p(File.join(fake_host, "usr", "bin"))
      gs = File.join(fake_host, "usr", "bin", "gnome-software")
      File.write(gs, "#!/bin/sh\n")
      File.chmod(gs, 0o755)

      sc = SystemView::Updater.detect_software_center(
        sandboxed: true,
        host_spawn: true,
        host_root_prefix: fake_host
      ).not_nil!
      sc.name.should eq("GNOME Software")
      sc.command.should eq(["flatpak-spawn", "--host", "gnome-software", "--details=de.magynhard.SystemView"])
    end
  end

  it "verifies SHA-256 and atomically replaces the running AppImage, rejecting corrupted downloads" do
    with_temp_dir do |dir|
      target = File.join(dir, "System_View-0.4.5-x86_64.AppImage")
      File.write(target, "old-appimage-binary")
      File.chmod(target, 0o755)

      new_bytes = "new-appimage-binary-0.4.6"
      new_tmp_src = File.join(dir, "release-src.AppImage")
      File.write(new_tmp_src, new_bytes)
      good_sha = SystemView::Updater.compute_sha256(new_tmp_src)

      rel = SystemView::UpdateReleaseInfo.new(
        version: "0.4.6",
        tag_name: "0.4.6",
        release_url: "https://github.com/magynhard/system-view.cr/releases/tag/0.4.6",
        notes: "New release",
        asset_name: "System_View-0.4.6-x86_64.AppImage",
        asset_url: "https://github.com/magynhard/system-view.cr/releases/download/0.4.6/System_View-0.4.6-x86_64.AppImage",
        sha256_url: "https://github.com/magynhard/system-view.cr/releases/download/0.4.6/System_View-0.4.6-x86_64.AppImage.sha256",
        asset_size: new_bytes.bytesize.to_u64
      )

      expect_raises(SystemView::UpdateError, /SHA-256/) do
        SystemView::Updater.install_appimage_update(
          rel,
          target,
          text_fetcher: ->(_u : String) { "#{good_sha}  System_View-0.4.6-x86_64.AppImage\n" },
          downloader: ->(_u : String, dest : String) { File.write(dest, "corrupted-bytes") }
        ) { |_| }
      end
      File.read(target).should eq("old-appimage-binary")

      stages = [] of String
      updated = SystemView::Updater.install_appimage_update(
        rel,
        target,
        text_fetcher: ->(_u : String) { "#{good_sha}  System_View-0.4.6-x86_64.AppImage\n" },
        downloader: ->(_u : String, dest : String) { File.write(dest, new_bytes) }
      ) { |prog| stages << prog.stage }

      updated.should eq(File.realpath(target))
      File.read(target).should eq(new_bytes)
      File::Info.executable?(target).should be_true
      stages.should contain("downloading")
      stages.should contain("verifying")
      stages.should contain("installing")
      stages.should contain("done")
    end
  end

  it "persists last_update_check_at in UpdateState" do
    with_temp_dir do |dir|
      state_path = File.join(dir, "update-check.json")
      state = SystemView::UpdateState.new(state_path)
      state.last_update_check_at.should be_nil

      now = Time.utc(2026, 12, 2, 9, 0, 0)
      state.record_update_check(now)
      state.last_update_check_at.should eq(now.to_rfc3339)

      reloaded = SystemView::UpdateState.new(state_path)
      reloaded.last_update_check_at.should eq(now.to_rfc3339)
    end
  end
end
