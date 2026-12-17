# 姿态估计实验

[论文第 3.4 节、图 4-2 和附录 C](https://ayanami-makima.github.io/3DDollFight/report/3DDollFight.pdf) 分别介绍姿态补全方法、双摄回放和训练验证。本目录只存参考结果，重新运行脚本会写入 `outputs`。

## 1. 用仓库数据复现附录 C

从仓库根目录运行。只需 uv 和 CPU。验证脚本核对数据划分、模型 SHA-256、四个预测时刻及平均误差，容差为 0.002 mm。

```powershell
uv sync --locked
uv run --locked python tools/pose_prediction/validate_cmu.py
```

[14 段 CMU 动作](../data/samples) 按受试者划分。10 段训练片段生成 8,415 个窗口，受试者 76 和 88 的 4 段片段生成 718 个验证窗口。以骨盆为原点，去除根关节，人工遮挡关节权重为 2，其余为 1。下表给出单个时刻和四个时刻的加权平均关节位置误差，单位为 mm。

| 预测器 | 当前帧 | +1 帧 | +2 帧 | +3 帧 | 平均 |
| --- | ---: | ---: | ---: | ---: | ---: |
| P1，8 帧历史 | 27.2240 | 31.2974 | 36.5355 | 42.2625 | 34.3298 |
| V2，多时间尺度 | 26.4187 | 30.4372 | 35.4976 | 41.1140 | 33.3669 |

[训练记录](training.json) 包含片段名、参数量和检查点哈希。[权重目录](../data/models) 中的 `pose-mlp-v1.bin` 是 V1 对照，`pose-mlp-p1.bin` 用于短历史对比，`pose-mlp.bin` 是最终 3,360 参数模型。单元测试会逐字节比较最终模型与 [Unity 运行时权重](../unity/Assets/Resources/DollFight/PosePrediction/pose-mlp.bytes)。

如需重训，可在独立的 PyTorch 2.5.1 环境中运行下面的命令。脚本先训练 P1，再使用其权重初始化 V2。原训练使用 NumPy 1.26.4、PyTorch 2.5.1+cu121、随机种子 2026，训练轮数分别为 50 和 60。不同硬件或依赖版本可能影响重训结果。

```powershell
uv run --locked --with torch==2.5.1 python tools/pose_prediction/train_v2.py --output outputs/retrain
```

## 2. 对照图 4-2 的连续回放

从一段双摄录制中按相机和人体 ID 分离 7 条轨迹、4,990 个数据包。每四包轮换遮挡肢体，连续遮挡一包或两包。按照相对骨盆的最近两次有效观测估计速度，阈值为 1.35 m/s。零相位下，四种方法在共同的 403 个高速遮挡关节观测上进行比较。

| 方法 | 结果键 | 平均误差 mm | P95 mm |
| --- | --- | ---: | ---: |
| 生物力学 | `biomechanics` | 95.098 | 350.987 |
| V1 | `baseline` | 84.987 | 258.879 |
| V2 原始预测 | `raw_v2` | 75.663 | 313.767 |
| V2 加稳定化 | `model` | 68.251 | 236.361 |

两种 V2 配置使用相同权重。稳定化使 P95 降低约 24.7%。参考值是被遮挡前的 SDK 观测，因此结果衡量的是这段录制上的关节恢复误差，不能直接推断真实人体定位精度。

- [stream.json](stream.json) 中的 `all.packet.fast_masked_joint` 对应上表。`by_camera` 给出分相机结果。
- [stream-phases.json](stream-phases.json) 将同一录制的遮挡起点分别平移 0 至 3 包，共 1,574 个高速遮挡观测。这四次运行共享原始录制。
- [long-window.json](long-window.json) 比较相同遮挡下的 8 帧和 16 帧输入，共 4,100 个配对窗口。

### 用本地骨骼记录复算

公开仓库不包含双摄原始记录。复算论文数值需使用课程补充材料中的 `body-frames.jsonl.gz`，也可传入包含它的 ZIP。把文件放在 `data/local`，或改用自己的录制路径。输入压缩格式变化会改变记录的文件名和哈希值。换用其他录制后，样本数和误差也会变化。

Windows 下的连续回放使用 [C# 评分器](../tools/pose_prediction/ScoreKalman.csproj)，直接编译 Unity 的姿态估计代码。安装 .NET 8 SDK，并将 `UNITY_CORE_MODULE` 指向 Unity 编辑器的 `UnityEngine.CoreModule.dll`。如果使用已有的评分器，可将 `DOLLFIGHT_SCORER` 指向 `ScoreKalman.dll`，并安装 .NET 8 Runtime。

```powershell
$env:UNITY_CORE_MODULE = 'C:\Program Files\Unity\Hub\Editor\6000.3.27f2\Editor\Data\Managed\UnityEngine\UnityEngine.CoreModule.dll'
$capture = 'data/local/body-frames.jsonl.gz'
uv run --locked python tools/pose_prediction/replay_stream.py --dual-capture $capture
uv run --locked python tools/pose_prediction/replay_stream.py --dual-capture $capture --all-phases
uv run --locked python tools/pose_prediction/benchmark_long.py --dual-capture $capture
uv run --locked python tools/pose_prediction/verify_mlp.py --dual-capture $capture --no-benchmark
```

前三个脚本的结果保存在 `outputs/pose-prediction`。最后一条命令比较 NumPy 和 C# 的预测坐标。另有 [固定 8 帧基准](../tools/pose_prediction/benchmark_v2.py)，用于对照录制窗口与合成遮挡。
