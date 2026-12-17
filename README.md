# Doll Fight 展示页

[在线浏览](https://ayanami-makima.github.io/3DDollFight/) · [项目代码](https://github.com/Ayanami-Makima/3DDollFight) · [团队仓库](https://github.com/PoesisQ/3DDollFight)

解压整个文件夹后，用浏览器打开 `index.html`。页面、字体、图片和视频都保存在本地，无需安装依赖。GitHub 和素材出处等外部链接需要联网。

- 右上角的 EN / 中文按钮切换语言。网页地址加 `?lang=en` 可以直接打开英文版。
- 首页的「项目报告 PDF」打开英文报告原件。「项目报告」区可按页预览、放大、跳转到指定章节或下载全文。在预览中可以用左右方向键翻页，按 Esc 关闭。
- 「技术实现」用报告图 1-2、3-5、3-7 和 4-3 介绍双路采集、关节补全、骨骼映射和格挡判定。点击插图可放大，图下链接可跳到报告对应页。
- 「视觉实测」按报告图 3-3 的两个采样时刻切换玩家骨架、深度图和游戏画面。图 4-2 的误差数据来自同一次双相机录像，图 3-6 的反弹过程放在「技能展示」中。
- 点击封面播放宣传片，点击技能、对战或现场录像打开播放器。短招式循环播放，四个大招和完整对局按正常速度播放一次。
- 查看图片或视频时可用弹窗下方的箭头切换，按 Esc 关闭。视频控件获得焦点时，方向键由浏览器处理。

## 文件与发布

向个人仓库的 `gh-pages` 分支推送后，GitHub Actions 会合并 `.trailer/` 中的分块，校验 SHA-256 后发布到 GitHub Pages。游戏代码保留在 `main` 分支。

网页压缩包中已包含完整的 `videos/trailer.mp4`。如果直接克隆网页分支，可在 Git Bash 中执行 `cat .trailer/clip-*.part > videos/trailer.mp4`，再用 `sha256sum -c .trailer/sha256` 校验。

`index.html` 是正文，`showcase.js` 存放媒体条目和交互逻辑，`style.css` 控制样式。`images/`、`videos/`、`fonts/`、`report/` 与入口文件保持相对位置即可。静态托管时，使用包含 `index.html` 的目录作为站点根目录，支持子路径部署。

英文报告原件位于 `report/3DDollFight.pdf`，发布时使用 `report/sha256` 校验。`report/pages/` 存放 22 页按需加载的预览图，`report/figures/` 存放从报告中提取的图像。

页面包含 15 段 H.264/AAC 视频，按需加载。首页使用 50 秒的真人混剪补光版（1080p、60 帧/秒），保留原宣传片的音轨和音量。其余视频做过响度平衡，岚掌、霜连两段在原有演出起点分别额外提升了 9 dB 和 10 dB。现场拍摄的 HDR 视频已转换为 SDR。

本地版本包含可辨认的现场人物和项目使用的角色、音乐等素材。对外公开前请确认相应的展示许可。
