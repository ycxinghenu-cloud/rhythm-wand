# PVE场景原型工程

## 已确认的兼容配置

- Unity：`6000.3.24f1`
- 模板：Universal 3D
- 渲染管线：URP `17.3.0`
- Renderer：Universal Renderer（非2D Renderer）
- Color Space：Linear
- 预览输出：`1920 × 1080`
- 单侧分屏：`960 × 1080`，比例`8:9`

## 开始工作

1. 使用Unity Hub打开本工程。
2. 等待右下角资源导入和脚本编译完成。
3. 确认Console中没有红色编译错误。
4. 点击顶部菜单`PVE Environment → Create or Open Prototype Scene`。
5. 在Game窗口选择`16:9`。
6. 把背景PNG导入`Assets/PVEEnvironment/Background`。
7. 将背景分配给场景中对应的`BG_`节点。
8. 使用`BossSizePlaceholder`检查Boss预留空间，但不要制作或接入Boss。

详细接入约定见：

```text
Assets/PVEEnvironment/Documentation/PVE_Environment_README.md
```

