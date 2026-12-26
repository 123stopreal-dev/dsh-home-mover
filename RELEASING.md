# 发布新版本

用户从 GitHub Releases 下载新版 `DSH-Mover.exe`。程序目前没有内置自动更新，用户需要手动下载新版本并替换旧文件。

## 版本号

使用 `v主版本.次版本.修订号`：

- 修复问题：`0.2.1`
- 增加功能：`0.3.0`
- 有不兼容改动：`1.0.0`

## 每次发布

### 1. 修改版本号

同步修改这几处，保持版本一致：

- `src/AssemblyInfo.cs` 中的 `AssemblyVersion` 和 `AssemblyFileVersion`
- `src/MainForm.cs` 中的 `AppVersion`
- `README.md` 中的“当前版本”
- `CHANGELOG.md` 添加新版本条目

### 2. 写更新日志

在 `CHANGELOG.md` 的顶部添加新版本，按“新增、更改、修复、测试”等分类写用户能看懂的改动。可以继续使用 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/) 的格式。

Release 说明建议直接使用该版本在 `CHANGELOG.md` 中的内容。

### 3. 构建和测试

```bat
build.cmd
selftest.cmd
tests\run-integration.cmd
```

全部通过后再发布。测试会临时修改当前用户的 `DSH_HOME`，结束后自动恢复。

### 4. 提交并推送

```bat
git add -A
git commit -m "Release v0.3.0"
git push origin main
git tag v0.3.0
git push origin v0.3.0
```

请把示例版本号 `0.3.0` 换成实际版本号。`dist/` 不进入 Git，`DSH-Mover.exe` 会作为 Release 附件上传。

### 5. 创建 GitHub Release

先把该版本的更新说明保存到 `obj\release-notes.md`，再运行：

```bat
gh release create v0.3.0 "dist\DSH-Mover.exe" --title "DSH-Mover 0.3.0" --notes-file "obj\release-notes.md"
```

如果没有把 `gh` 加入 PATH，可以使用完整路径：

```bat
"E:\Tools\GitHubCLI\bin\gh.exe" release create v0.3.0 "dist\DSH-Mover.exe" --title "DSH-Mover 0.3.0" --notes-file "obj\release-notes.md"
```

也可以在 GitHub 网页上进入 Releases，点击 **Draft a new release** 手动填写说明并上传 exe。

### 6. 检查结果

打开 GitHub 仓库的 Releases 页面，确认：

- 版本号、标题和更新说明正确
- `DSH-Mover.exe` 已作为附件上传
- 版本显示为 Latest release
- 仓库首页的更新日志链接可以打开

## 修改已有版本的日志

直接编辑 `CHANGELOG.md` 并提交。GitHub Release 的说明可以在网页上点击 **Edit release** 修改，或者用命令行：

```bat
gh release edit v0.3.0 --notes-file "obj\release-notes.md"
```

修改后记得提交 `CHANGELOG.md`，避免仓库内日志和 Release 说明不一致。

## 授权提醒

本机的 GitHub CLI 在 `E:\Tools\GitHubCLI`，Git 已配置使用它。若推送或发布提示授权过期，运行：

```bat
gh auth login
```

然后按提示在浏览器中完成授权。
