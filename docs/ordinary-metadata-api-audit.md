# 普通扫描逐文件元信息接口审查（C106）

日期：2026-12-01。基线：`d171647`。范围仅为代码与微软公开接口的只读审查；未运行扫描、创建测试文件或修改正式软件。

## 当前合同

`NativeStorage.TryReadSnapshot` 对每个文件使用同一元信息句柄：先尝试排斥写共享的打开，遇共享冲突或拒绝时以只读属性方式重试并记录“可能正在写入”；随后取得实际属性与修改时间、卷与文件身份、逻辑大小、分配大小及硬链接数。实际属性为压缩或稀疏时，再取 `FileCompressionInfo`。目录枚举给出的属性和大小只是提示，不能在文件变化时直接替代这些核验。当前代码位于 `NativeStorage.cs`。

## 接口核对

| 候选 | 能提供什么 | 不能直接替代的原因 |
| --- | --- | --- |
| `FILE_ID_EXTD_DIR_INFO` 批量目录项 | 文件名、128 位文件 ID、时间、逻辑与分配大小、属性 | 没有硬链接数和本次句柄的打开/共享结果；目录信息也可能与随后打开的叶对象不同。不能删掉每叶核验。 |
| `GetFileInformationByHandleEx` | `FileIdInfo` 给卷序列号与 128 位 ID；`FileStandardInfo` 给逻辑/分配大小、硬链接数和删除状态；`FileCompressionInfo` 给压缩大小 | Win32 `FILE_INFO_BY_HANDLE_CLASS` 没有一个包含这些字段和修改时间的 `FileStatInfo` 值。现有的几个查询不能简单合并成一次同句柄 Win32 调用。 |
| `GetFileInformationByName(FileStatByNameInfo)` | 按路径返回一个 `FILE_STAT_INFORMATION`，含时间、逻辑/分配大小及硬链接数 | 微软将该页面标记为涉及预发布产品；按路径返回而不交付文件句柄，结构只含 64 位文件 ID、没有卷序列号，也无法保留当前打开/共享判定。其页面没有给出可用于本项目 Windows 10 22H2 基线的最低客户端承诺。 |
| `FILE_STAT_BASIC_INFORMATION` | 包括 128 位文件 ID 和卷序列号等字段 | 官方结构页面注明最低客户端为 Windows 11 24H2，不能作为 Windows 10 22H2 正式路径。 |

`NtQueryInformationFile(FileStatInformation)` 是内核/驱动接口说明中的查询类别，不能把它当作已验证的 Win32 `GetFileInformationByHandleEx` 类别。即使另做原型，也必须先证明同句柄、兼容性、压缩/稀疏和失败回退，不能因字段相似而替换当前路径。

## 判断与下一步

**目前没有已证实可直接减少正式扫描系统调用、同时保持统计合同与 Windows 10 22H2 兼容的 Win32 替代。** 不改正式扫描，也不承诺提速。

C105 的读取计时把逐项匹配断言算入，而完整扫描指纹核对在停表后；这两个数字不能相减或推断精确耗时占比。下一项只改测试工具：把读取结果写入预分配数组、停表后核对，并在自有目录交替测“按产品参数打开并关闭句柄”的成本代理；完整扫描指纹补核修改时间与写入中状态。只用测试自身创建的文件，不将代理时间与完整读取相减，不访问个人卷或改产品。

## 微软文档

- [FILE_INFO_BY_HANDLE_CLASS](https://learn.microsoft.com/en-us/windows/win32/api/minwinbase/ne-minwinbase-file_info_by_handle_class)
- [FILE_ID_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_id_info)、[FILE_STANDARD_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_standard_info)、[FILE_COMPRESSION_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_compression_info)
- [FILE_ID_EXTD_DIR_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_id_extd_dir_info)
- [GetFileInformationByName](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getfileinformationbyname)、[FILE_STAT_INFORMATION](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/ns-ntifs-_file_stat_information)、[FILE_STAT_BASIC_INFORMATION](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/ns-ntifs-file_stat_basic_information)
