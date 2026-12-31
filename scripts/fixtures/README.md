# 回归测试夹具说明

本目录中的二进制文件仅用于自动化回归测试旧格式文件的在线预览能力，不参与应用运行时，也不随生产包发布：

- `preview-sample.doc`：旧版 Word `.doc` 夹具，取自 Apache POI 测试数据（Apache-2.0）。
- `preview-sample.xls`：旧版 Excel `.xls` 夹具，取自 Apache POI 测试数据（Apache-2.0）。
- `preview-sample.rar`：`.rar` 压缩包夹具，取自 SharpCompress 测试归档（MIT）。

`scripts/smoke-test.ps1` 会通过文件上传接口上传并在验证完成后删除对应记录；`scripts/e2e-regression.cjs` 会在文件管理页上传并验证在线预览渲染。新增或替换夹具时请同步登记来源与许可证到 `docs/09-安全与许可证合规.md`。
