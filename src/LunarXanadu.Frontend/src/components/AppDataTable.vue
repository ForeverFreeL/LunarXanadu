<!--
  文件说明：src/LunarXanadu.Frontend/src/components/AppDataTable.vue
  模块职责：全局通用数据表格组件，以 vxe-grid 为内核统一承载业务页面的列表、分页、树表、行选中与表格工具栏。
  主要功能：
  - 兼容原 Ant Design Vue a-table 的 columns/dataSource/bodyCell/pagination 使用方式，降低各业务页面迁移成本；
  - 启用 vxe-grid 自带工具栏的刷新、导入、导出（CSV/XLSX/HTML/XML/TXT）、打印、放大还原与列设置能力；
  - 将 Ant 风格的 bodyCell 插槽适配为 vxe 列默认插槽，未命中自定义渲染时回退展示原始字段值；
  - 支持后端分页透传 change 事件与纯前端本地分页（无 total 的内联分页对象）自动切片；
  - 支持树形表格的展开行键映射、自定义行点击及行样式。
  数据流：业务页面传入响应式 columns 与 dataSource，本组件转换为 vxe-grid 配置并渲染；
          分页变化时抛出 change({ current, pageSize }) 由页面更新查询条件并重新请求接口。
-->
<template>
  <!-- 根容器承接 data-testid 等透传属性，保证 E2E 通过 tbody tr 仍可定位到内部 vxe 表格行 -->
  <div class="app-data-table" v-bind="$attrs">
    <vxe-grid
      ref="gridRef"
      :columns="vxeColumns"
      :data="displayRows"
      :loading="loading"
      :size="vxeSize"
      :row-config="vxeRowConfig"
      :tree-config="vxeTreeConfig"
      :pager-config="vxePagerConfig"
      :toolbar-config="toolbarConfig"
      :zoom-config="zoomConfig"
      :import-config="importConfig"
      :export-config="exportConfig"
      :print-config="printConfig"
      :row-class-name="resolvedRowClassName"
      :row-style="resolvedRowStyle"
      :empty-text="emptyText"
      :show-header-overflow="true"
      @page-change="handlePageChange"
      @cell-click="handleCellClick"
      @toggle-tree-expand="handleTreeExpandChange"
    />
  </div>
</template>

<script setup>
/**
 * 脚本逻辑分区：
 * 1. 接收业务页面原始表格属性并声明可触发事件；
 * 2. 将 Ant 列定义转换为 vxe 列配置，在列默认插槽内桥接页面的 bodyCell 插槽；
 * 3. 组装工具栏、分页、树表、导入导出、放大及行交互配置；
 * 4. 处理分页变化与树节点展开事件，向业务页面回传兼容旧逻辑的数据结构。
 */
import { Comment, Fragment, Text, computed, getCurrentInstance, nextTick, ref, useSlots } from 'vue';
import { useRoute } from 'vue-router';
import dayjs from 'dayjs';

// 组件属性：保留 a-table 原有属性名，页面迁移时只需替换标签名即可继续工作
const props = defineProps({
  // 表格列定义，沿用 Ant 结构（title/dataIndex/key/width/fixed/ellipsis/align）
  columns: {
    type: Array,
    default: () => [],
  },
  // 表格数据集合，后端分页时为当前页数据，本地分页时为完整数据集
  dataSource: {
    type: Array,
    default: () => [],
  },
  // 表格加载状态，透传给 vxe-grid 显示加载遮罩
  loading: {
    type: Boolean,
    default: false,
  },
  // 分页配置：false 关闭分页；响应式对象含 total 时走后端分页；无 total 的内联对象走本地分页
  pagination: {
    type: [Object, Boolean],
    default: false,
  },
  // 行主键字段名，用作 vxe row-config.keyField 以及树表节点标识
  rowKey: {
    type: String,
    default: 'id',
  },
  // 表格尺寸，Ant 的 small 映射为 vxe 的 small，其余使用 medium
  size: {
    type: String,
    default: 'medium',
  },
  // 兼容 Ant 的 scroll 属性（当前由 vxe 按列宽自动横向滚动，无需额外传递）
  scroll: {
    type: Object,
    default: undefined,
  },
  // 自定义行交互：Ant 风格函数，返回 { onClick, style } 等对象
  customRow: {
    type: Function,
    default: undefined,
  },
  // 自定义行类名：字符串或 (record) => string，用于选中行高亮
  rowClassName: {
    type: [String, Function],
    default: '',
  },
  // 树形表格展开的行键集合；传入该属性即启用 vxe 树形表格模式
  expandedRowKeys: {
    type: Array,
    default: undefined,
  },
  // Ant 空状态配置，仅使用 emptyText 作为 vxe 空数据文案
  locale: {
    type: Object,
    default: undefined,
  },
  // 导出文件名前缀，未传时使用当前路由标题
  exportName: {
    type: String,
    default: '',
  },
  // 是否显示 vxe 表格工具栏：弹窗内选择表/字段等辅助表格可关闭工具栏，避免导入导出等按钮干扰选择操作
  showToolbar: {
    type: Boolean,
    default: true,
  },
});

// 组件事件：change 兼容 a-table 分页参数，refresh 供页面重新请求数据，expanded-rows-change 同步树表展开结果
const emit = defineEmits(['change', 'refresh', 'expanded-rows-change']);

// 读取父级作用域下的 bodyCell 插槽与当前路由标题（用于默认导出文件名）
const slots = useSlots();
const route = useRoute();
// 当前组件实例：用于判断业务页面是否传入 @refresh 监听，未传入时刷新按钮降级为重新载入当前数据源
const instance = getCurrentInstance();

// vxe-grid 实例引用：用于树节点展开后读取展开记录，计算同步给页面的展开键
const gridRef = ref(null);

// 本地分页组件内部维护的当前页码，仅在分页对象没有 total 时生效
const localCurrentPage = ref(1);

// 识别操作列：操作按钮列不绑定导出字段，避免把按钮文本写入导出结果
const ACTION_COLUMN_KEYS = ['actions', 'action', 'operate'];

// 是否树形模式：只要页面传入 expandedRowKeys（菜单、机构树表）即启用
const isTree = computed(() => Array.isArray(props.expandedRowKeys));

// 是否为本地分页：内联分页对象没有 total，说明数据已在页面一次性加载，由本组件切片展示
const isLocalPagination = computed(() => {
  return Boolean(props.pagination) && typeof props.pagination === 'object' && typeof props.pagination.total !== 'number';
});

// 从对象中按 dataIndex（支持点路径）读取原始字段值，用于 bodyCell 未匹配时的默认展示
function readFieldValue(record, dataIndex) {
  if (!record || dataIndex === undefined || dataIndex === null) return '';
  if (typeof dataIndex === 'string' && dataIndex.includes('.')) {
    return dataIndex.split('.').reduce((value, key) => (value == null ? undefined : value[key]), record);
  }
  return record[dataIndex];
}

// 递归判断插槽返回值是否包含真正可渲染内容，用于过滤 v-if 分支未命中产生的注释/空文本节点
function hasRenderableContent(nodes) {
  if (nodes === null || nodes === undefined) return false;
  if (Array.isArray(nodes)) {
    return nodes.some((node) => hasRenderableContent(node));
  }
  if (typeof nodes === 'string' || typeof nodes === 'number') {
    return String(nodes).trim() !== '';
  }
  if (typeof nodes !== 'object') return true;
  if (nodes.type === Comment) return false;
  if (nodes.type === Text) return String(nodes.children || '').trim() !== '';
  if (nodes.type === Fragment) return hasRenderableContent(nodes.children);
  return true;
}

// 渲染单元格：优先调用页面原有 bodyCell 插槽；若该列没有任何自定义内容则回退显示字段原始值
function renderBodyCell(antColumn, record) {
  const parentSlot = slots.bodyCell;
  if (parentSlot) {
    const rendered = parentSlot({ column: antColumn, record });
    if (hasRenderableContent(rendered)) {
      return rendered;
    }
  }
  const value = readFieldValue(record, antColumn.dataIndex);
  if (value === null || value === undefined) return '';
  return value === '' ? '' : String(value);
}

// 将 Ant 列定义转换为 vxe-grid 列配置，并为每列绑定统一的单元格渲染器
const vxeColumns = computed(() => {
  return props.columns.map((column, index) => {
    const key = column.key || (typeof column.dataIndex === 'string' ? column.dataIndex : `col_${index}`);
    const antColumn = { ...column, key };
    // 操作列不设置 field，vxe 默认导出逻辑会自动排除无字段列；其他列保留字段用于导出
    const isActionColumn = ACTION_COLUMN_KEYS.includes(String(key));
    const field = typeof column.dataIndex === 'string' ? column.dataIndex : isActionColumn ? undefined : column.key;
    const vxeColumn = {
      field,
      title: column.title,
      width: column.width,
      minWidth: column.minWidth,
      align: column.align,
      fixed: column.fixed === true ? 'left' : column.fixed,
      // 省略列使用 vxe tooltip 模式，鼠标悬停可查看被截断字段/注释全文
      showOverflow: column.ellipsis ? 'tooltip' : undefined,
      // 列默认插槽使用函数形式，vxe 渲染时调用 renderBodyCell 完成插槽桥接与默认值回退
      slots: {
        default: ({ row }) => renderBodyCell(antColumn, row),
      },
    };
    // 树形表格把展开图标放在首列，和原 Ant 树表展示位置保持一致
    if (isTree.value && index === 0) {
      vxeColumn.treeNode = true;
    }
    return vxeColumn;
  });
});

// 本地分页时截取当前页数据；后端分页直接展示接口返回的当前页数据
const displayRows = computed(() => {
  if (!isLocalPagination.value) return props.dataSource || [];
  const pageSize = Number(props.pagination.pageSize) || 10;
  const maxPage = Math.max(1, Math.ceil((props.dataSource?.length || 0) / pageSize));
  const current = Math.min(Math.max(1, localCurrentPage.value), maxPage);
  const start = (current - 1) * pageSize;
  return (props.dataSource || []).slice(start, start + pageSize);
});

// 表格尺寸映射：兼容 Ant 的 small 与默认尺寸
const vxeSize = computed(() => (props.size === 'small' ? 'small' : 'medium'));

// 行配置：指定唯一主键字段，保证树表展开、导出与内部行标识稳定
const vxeRowConfig = computed(() => ({
  keyField: props.rowKey || 'id',
  isHover: true,
}));

// 树表配置：传入展开行键集合即可在首次加载时展开对应节点，后续展开/收起由 vxe 内部维护
const vxeTreeConfig = computed(() => {
  if (!isTree.value) return undefined;
  return {
    childrenField: 'children',
    expandRowKeys: props.expandedRowKeys || [],
    showIcon: true,
  };
});

// 分页配置：兼容响应式后端分页对象与内联本地分页对象
const vxePagerConfig = computed(() => {
  const pager = props.pagination;
  if (!pager || typeof pager !== 'object') {
    return { enabled: false };
  }
  const localMode = isLocalPagination.value;
  const pageSize = Number(pager.pageSize) || 10;
  const total = localMode ? (props.dataSource?.length || 0) : Number(pager.total) || 0;
  // 本地分页当前页限制在有效页码范围内，避免数据量减少后页码越界显示空页
  const maxLocalPage = Math.max(1, Math.ceil(total / pageSize));
  const currentPage = localMode
    ? Math.min(Math.max(1, localCurrentPage.value), maxLocalPage)
    : Number(pager.current) || 1;
  // 页码工具条布局：本地分页和普通后端分页默认展示总数、上下页与页码跳转
  const layouts = ['Total', 'PrevJump', 'PrevPage', 'Number', 'NextPage', 'NextJump'];
  // 原 a-table 传入 showSizeChanger/showQuickJumper 时保留对应交互能力
  if (!localMode && pager.showSizeChanger) {
    layouts.push('Sizes');
  }
  if (!localMode && pager.showQuickJumper) {
    layouts.push('Jump');
  }
  return {
    enabled: true,
    currentPage,
    pageSize,
    total,
    pageSizes: [10, 20, 50, 100],
    pagerCount: 7,
    layouts,
  };
});

// 导出/打印文件名：优先使用页面传入的名称，其次使用路由标题，并移除文件名非法字符
const exportBaseName = computed(() => {
  const rawName = props.exportName || route.meta?.title || '表格数据';
  return String(rawName).replace(/[\\/:*?"<>|]/g, '').trim() || '表格数据';
});

// 工具栏配置：启用 vxe 内置刷新、导入、导出、打印、放大还原与列设置
const toolbarConfig = computed(() => ({
  enabled: props.showToolbar,
  size: 'small',
  // 刷新按钮优先触发页面 @refresh 重新请求后端；模态框内静态表格未监听事件时用当前数据源重载表格
  refresh: {
    queryMethod: () => {
      if (instance?.vnode.props?.onRefresh) {
        emit('refresh');
        return;
      }
      return gridRef.value?.reloadData?.(props.dataSource || []);
    },
  },
  // 树表不支持 vxe 原生行导入，树形表格隐藏导入按钮避免误导用户；其他表格全部开启
  import: !isTree.value,
  export: true,
  print: true,
  zoom: true,
  custom: true,
  // 工具栏左侧自定义按钮插槽：承载各业务页面迁移过来的新增、导入、导出等页面级操作按钮；
  // Vue 对带连字符的插槽名保留 #toolbar-buttons 原键名，同时兼容驼峰访问方式
  slots: {
    buttons: () => {
      const toolbarButtonsSlot = slots['toolbar-buttons'] || slots.toolbarButtons;
      return toolbarButtonsSlot ? toolbarButtonsSlot() : [];
    },
  },
}));

// 放大配置：允许按 Esc 退出全屏放大，与 vxe-grid 内置 zoom 能力配合
const zoomConfig = { escRestore: true };

// 导入配置：开启 vxe 支持的 CSV/XLSX/HTML/XML/TXT 类型，默认覆盖当前表格展示行
const importConfig = {
  enabled: true,
  types: ['csv', 'xlsx', 'html', 'xml', 'txt'],
  mode: 'covering',
  modes: ['covering', 'insertTop'],
};

// 导出配置：导出文件名按路由标题加时间戳生成，支持当前页与全部数据模式
const exportConfig = computed(() => ({
  enabled: true,
  types: ['csv', 'xlsx', 'html', 'xml', 'txt'],
  filename: () => `${exportBaseName.value}_${dayjs().format('YYYYMMDDHHmmss')}`,
  sheetName: exportBaseName.value,
}));

// 打印配置：仅提供启用标记，使用 vxe 默认打印面板与打印标题
const printConfig = { enabled: true };

// 空数据提示文案：优先使用页面 locale.emptyText，否则使用默认中文提示
const emptyText = computed(() => props.locale?.emptyText || '暂无数据');

// 解析自定义行配置，兼容自定义行函数为空的场景
function resolveCustomRow(record) {
  if (typeof props.customRow !== 'function') return null;
  return props.customRow(record) || null;
}

// 合并页面行类名与自定义行样式，供 vxe-grid 渲染行节点时调用
function resolvedRowClassName({ row }) {
  const baseName = typeof props.rowClassName === 'function' ? props.rowClassName(row) : props.rowClassName;
  const customConf = resolveCustomRow(row);
  return [baseName, customConf?.className].filter(Boolean).join(' ');
}

// 自定义行样式：从 Ant 风格 customRow 返回对象的 style 中读取，例如选中态鼠标手型
function resolvedRowStyle({ row }) {
  const customConf = resolveCustomRow(row);
  return customConf?.style || {};
}

// 单元格点击：转发给 customRow 的 onClick，保留字典类型、代码生成表列表的行点击选择逻辑
function handleCellClick(params) {
  const customConf = resolveCustomRow(params.row);
  if (customConf?.onClick) {
    customConf.onClick(params.event || params.$event);
  }
}

// 分页变化：本地分页只更新内部页码，后端分页按原 a-table 结构抛出 change({ current, pageSize })
function handlePageChange(params) {
  const current = params.currentPage;
  const pageSize = params.pageSize;
  if (isLocalPagination.value) {
    localCurrentPage.value = current;
    return;
  }
  emit('change', { current, pageSize });
}

// 树节点展开/收起后收集当前展开记录，回传展开键集合给页面同步 expandedKeys 状态
function handleTreeExpandChange() {
  if (!isTree.value) return;
  nextTick(() => {
    const grid = gridRef.value;
    if (!grid || typeof grid.getTreeExpandRecords !== 'function') return;
    const records = grid.getTreeExpandRecords() || [];
    const keyField = props.rowKey || 'id';
    emit(
      'expanded-rows-change',
      records.map((record) => record[keyField]),
    );
  });
}
</script>

<style scoped>
/* 表格根容器占满卡片宽度，保证 vxe-grid 横向滚动与列宽自适应正常计算 */
.app-data-table {
  width: 100%;
}

/* 工具栏与表格之间保留轻量间距，并让内置工具按钮继承主题蓝色视觉 */
.app-data-table :deep(.vxe-grid--toolbar-wrapper) {
  margin-bottom: 8px;
}

/* 工具栏整体留出呼吸感与左右分组间隔，避免页面操作按钮与右侧内置工具图标挤在一起 */
.app-data-table :deep(.vxe-toolbar) {
  min-height: 36px;
  padding: 4px 0;
  gap: 16px;
}

/* 工具栏左侧业务操作按钮组：vxe 会把按钮插槽内容包在 .vxe-button--item-wrapper 内，间距必须作用在该实际容器 */
.app-data-table :deep(.vxe-toolbar .vxe-buttons--wrapper) {
  display: flex;
  align-items: center;
}

/* 左侧自定义按钮（导出、导入、新增等）之间保留 12px 间距，视觉上更舒展并与右侧图标垂直居中 */
.app-data-table :deep(.vxe-toolbar .vxe-button--item-wrapper) {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
  align-items: center;
}

/* 覆盖原 Ant 选中行样式：使用半透明主题色适配亮暗模式，避免暗色模式下出现亮白色块 */
.app-data-table :deep(.vxe-body--row.selected-row > td) {
  background: rgba(22, 119, 255, 0.18) !important;
}
</style>
