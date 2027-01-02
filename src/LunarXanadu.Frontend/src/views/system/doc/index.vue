<!-- 文件说明：文档中心页面（system/doc/index.vue），展示分类树与修改记录、统计、文档列表/卡片、上传编辑、回收站、权限与分享管理。
  主要职责：左侧分类树与分类修改记录，右侧文档统计、筛选、列表/卡片视图、上传编辑、回收站、
            权限管理、分享管理与公开分享链接；文档文件内容复用系统文件上传接口。
-->
<template>
  <div>
    <a-row :gutter="12">
      <!-- 左侧分类树 -->
      <a-col :xs="24" :md="6" :lg="5">
        <a-card class="page-card" :bordered="false" title="文档分类" size="small">
          <template #extra>
            <a-space :size="4">
              <a-button v-if="can('system:doc:create')" type="link" size="small" data-testid="doc-category-add" @click="openCategoryModal(null)">新增</a-button>
              <a-button v-if="can('system:doc:update')" type="link" size="small" :disabled="!selectedCategoryId" @click="openCategoryModal(currentCategory)">编辑</a-button>
              <a-button v-if="can('system:doc:list')" type="link" size="small" :disabled="!selectedCategoryId" @click="openCategoryLogs">记录</a-button>
            </a-space>
          </template>
          <a-tree
            :tree-data="categoryTreeData"
            :selected-keys="[String(selectedCategoryId || 0)]"
            block-node
            default-expand-all
            @select="handleCategorySelect"
          />
          <a-divider style="margin: 12px 0" />
          <a-button v-if="can('system:doc:update')" block size="small" data-testid="doc-tag-manage" @click="openTagModal">标签管理</a-button>
        </a-card>
      </a-col>

      <!-- 右侧主区域 -->
      <a-col :xs="24" :md="18" :lg="19">
        <a-card class="page-card" :bordered="false">
          <!-- 统计卡片 -->
          <a-row :gutter="10" class="stat-row" data-testid="doc-stats">
            <a-col :xs="12" :sm="8" :md="4">
              <div class="stat-card"><div class="stat-value">{{ stats.totalCount }}</div><div class="stat-label">文档总数</div></div>
            </a-col>
            <a-col :xs="12" :sm="8" :md="4">
              <div class="stat-card"><div class="stat-value">{{ formatSize(stats.totalSize) }}</div><div class="stat-label">总大小</div></div>
            </a-col>
            <a-col :xs="12" :sm="8" :md="4">
              <div class="stat-card"><div class="stat-value">{{ stats.todayUploads }}</div><div class="stat-label">今日上传</div></div>
            </a-col>
            <a-col :xs="12" :sm="8" :md="4">
              <div class="stat-card"><div class="stat-value">{{ stats.todayVisits }}</div><div class="stat-label">今日访问</div></div>
            </a-col>
            <a-col :xs="12" :sm="8" :md="4">
              <div class="stat-card"><div class="stat-value">{{ stats.shareCount }}</div><div class="stat-label">有效分享</div></div>
            </a-col>
            <a-col :xs="12" :sm="8" :md="4">
              <div class="stat-card"><div class="stat-value">{{ stats.recycleCount }}</div><div class="stat-label">回收站</div></div>
            </a-col>
          </a-row>
          <div class="dist-row" v-if="stats.byType?.length || stats.byCategory?.length">
            <a-space wrap>
              <a-tag v-for="item in stats.byType" :key="'t-' + item.name" color="blue">{{ typeLabel(item.name) }}：{{ item.count }}</a-tag>
              <a-tag v-for="item in stats.byCategory" :key="'c-' + item.name" color="purple">{{ item.name }}：{{ item.count }}</a-tag>
            </a-space>
          </div>

          <!-- 工具栏 -->
          <div class="toolbar">
            <div class="toolbar-left">
              <a-input v-model:value="query.keyword" placeholder="文档标题 / 编号 / 文件名" allow-clear style="width: 210px" data-testid="doc-keyword" @press-enter="handleSearch" />
              <a-select v-model:value="query.tagId" placeholder="标签" allow-clear style="width: 120px" :options="tagOptions" />
              <a-select v-model:value="query.fileType" placeholder="类型" allow-clear style="width: 110px" :options="typeOptions" />
              <a-select v-if="!query.recycle" v-model:value="query.status" placeholder="状态" allow-clear style="width: 100px" :options="docStatusOptions" />
              <a-button type="primary" @click="handleSearch"><template #icon><SearchOutlined /></template>{{ t('common.search') }}</a-button>
              <a-button @click="handleReset"><template #icon><ReloadOutlined /></template>{{ t('common.reset') }}</a-button>
              <a-checkbox v-model:checked="query.recycle" data-testid="doc-recycle-toggle" @change="handleRecycleChange">回收站</a-checkbox>
            </div>
            <div class="toolbar-right">
              <a-radio-group v-model:value="viewMode" size="small" option-type="button" :options="viewModeOptions" @change="loadDocs" />
              <a-button v-if="can('system:doc:create') && !query.recycle" type="primary" data-testid="doc-create" @click="openDocModal(null)">上传文档</a-button>
            </div>
          </div>

          <!-- 批量操作栏 -->
          <div v-if="selectedRowKeys.length" class="batch-bar" data-testid="doc-batch-bar">
            <span>已选择 {{ selectedRowKeys.length }} 项</span>
            <a-space wrap>
              <template v-if="!query.recycle">
                <a-button size="small" @click="handleBatchDownload">批量下载</a-button>
                <a-button v-if="can('system:doc:update')" size="small" @click="moveModal.open = true">批量转移</a-button>
                <a-button v-if="can('system:doc:delete')" size="small" danger @click="handleBatchDelete">批量删除</a-button>
              </template>
              <template v-else>
                <a-button size="small" @click="handleBatchRestore">批量恢复</a-button>
                <a-button v-if="can('system:doc:delete')" size="small" danger @click="handleBatchPurge">彻底删除</a-button>
              </template>
            </a-space>
          </div>

          <!-- 列表视图 -->
          <a-spin :spinning="loading">
            <template v-if="viewMode === 'list'">
              <a-table
                row-key="id"
                size="small"
                :columns="columns"
                :data-source="rows"
                :pagination="false"
                :row-selection="{ selectedRowKeys, onChange: handleSelectionChange }"
                :scroll="{ x: 1150 }"
                data-testid="doc-table"
              >
                <template #bodyCell="{ column, record }">
                  <template v-if="column.key === 'title'">
                    <a class="doc-title-link" @click="openPreview(record)">{{ record.title }}</a>
                    <div class="doc-sub">{{ record.docNo }} · {{ record.fileName }}</div>
                  </template>
                  <template v-else-if="column.key === 'category'">{{ record.categoryName || '未分类' }}</template>
                  <template v-else-if="column.key === 'tags'">
                    <a-tag v-for="tag in record.tags || []" :key="tag.id" :color="tag.color || 'blue'">{{ tag.name }}</a-tag>
                  </template>
                  <template v-else-if="column.key === 'fileType'">
                    <a-tag>{{ typeLabel(record.fileType) }}</a-tag>
                  </template>
                  <template v-else-if="column.key === 'fileSize'">{{ formatSize(record.fileSize) }}</template>
                  <template v-else-if="column.key === 'status'">
                    <a-tag v-if="record.isDeleted" color="red">回收站</a-tag>
                    <a-tag v-else :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '已发布' : '草稿' }}</a-tag>
                  </template>
                  <template v-else-if="column.key === 'createTime'">{{ formatTime(record.createTime) }}</template>
                  <template v-else-if="column.key === 'actions'">
                    <div class="table-actions">
                      <template v-if="!record.isDeleted">
                        <a-button type="link" size="small" @click="openPreview(record)">预览</a-button>
                        <a-button v-if="record.canDownload" type="link" size="small" @click="handleDownload(record)">下载</a-button>
                        <a-button v-if="record.canManagePermission" type="link" size="small" @click="openPermissionModal(record)">权限</a-button>
                        <a-button v-if="record.canShare" type="link" size="small" @click="openShareModal(record)">分享</a-button>
                        <a-button v-if="record.canEdit" type="link" size="small" @click="openDocModal(record)">编辑</a-button>
                        <a-button v-if="record.canDelete" type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
                      </template>
                      <template v-else>
                        <a-button v-if="can('system:doc:delete')" type="link" size="small" @click="handleRestore(record)">恢复</a-button>
                        <a-button v-if="can('system:doc:delete')" type="link" size="small" danger @click="handlePurge(record)">彻底删除</a-button>
                      </template>
                    </div>
                  </template>
                </template>
              </a-table>
            </template>
            <template v-else>
              <a-empty v-if="!rows.length" description="暂无文档" />
              <a-row v-else :gutter="[12, 12]" data-testid="doc-cards">
                <a-col v-for="record in rows" :key="record.id" :xs="24" :sm="12" :md="8" :lg="6">
                  <a-card size="small" class="doc-card">
                    <div class="doc-card-head">
                      <span class="doc-card-title" @click="openPreview(record)">{{ record.title }}</span>
                      <a-tag v-if="record.isDeleted" color="red">回收站</a-tag>
                      <a-tag v-else :color="record.status === 1 ? 'green' : 'default'">{{ record.status === 1 ? '已发布' : '草稿' }}</a-tag>
                    </div>
                    <div class="doc-sub">{{ record.docNo }} · {{ typeLabel(record.fileType) }} · {{ formatSize(record.fileSize) }}</div>
                    <div class="doc-card-tags">
                      <a-tag v-for="tag in record.tags || []" :key="tag.id" :color="tag.color || 'blue'">{{ tag.name }}</a-tag>
                    </div>
                    <div class="doc-card-actions">
                      <template v-if="!record.isDeleted">
                        <a-button size="small" @click="openPreview(record)">预览</a-button>
                        <a-button v-if="record.canDownload" size="small" @click="handleDownload(record)">下载</a-button>
                        <a-button v-if="record.canShare" size="small" @click="openShareModal(record)">分享</a-button>
                        <a-button v-if="record.canEdit" size="small" @click="openDocModal(record)">编辑</a-button>
                        <a-button v-if="record.canDelete" size="small" danger @click="handleDelete(record)">删除</a-button>
                      </template>
                      <template v-else>
                        <a-button v-if="can('system:doc:delete')" size="small" @click="handleRestore(record)">恢复</a-button>
                        <a-button v-if="can('system:doc:delete')" size="small" danger @click="handlePurge(record)">彻底删除</a-button>
                      </template>
                    </div>
                  </a-card>
                </a-col>
              </a-row>
            </template>
            <a-pagination
              class="doc-pager"
              :current="pagination.current"
              :page-size="pagination.pageSize"
              :total="pagination.total"
              :show-size-changer="true"
              :show-total="(total) => `共 ${total} 条`"
              @change="handlePageChange"
            />
          </a-spin>
        </a-card>
      </a-col>
    </a-row>

    <!-- 分类新增/编辑弹窗 -->
    <a-modal v-model:open="categoryModal.open" :title="categoryModal.id ? '编辑分类' : '新增分类'" :confirm-loading="categoryModal.saving" width="520px" destroy-on-close @ok="saveCategory">
      <a-form layout="vertical">
        <a-form-item label="父分类">
          <a-tree-select v-model:value="categoryModal.parentId" :tree-data="parentTreeData" tree-default-expand-all :field-names="{ label: 'name', value: 'id', children: 'children' }" placeholder="顶级分类" allow-clear style="width: 100%" />
        </a-form-item>
        <a-form-item label="分类名称" required><a-input v-model:value="categoryModal.name" :maxlength="64" data-testid="doc-category-name" /></a-form-item>
        <a-form-item label="分类编码" required><a-input v-model:value="categoryModal.code" :maxlength="64" data-testid="doc-category-code" /></a-form-item>
        <a-form-item label="颜色"><a-input v-model:value="categoryModal.color" :maxlength="32" placeholder="#1677ff" /></a-form-item>
        <a-form-item label="排序"><a-input-number v-model:value="categoryModal.sortNo" style="width: 100%" /></a-form-item>
        <a-form-item label="描述"><a-textarea v-model:value="categoryModal.description" :rows="2" :maxlength="500" /></a-form-item>
      </a-form>
    </a-modal>

    <!-- 分类修改记录弹窗 -->
    <a-modal v-model:open="categoryLogs.open" title="分类修改记录" width="620px" :footer="null" destroy-on-close>
      <a-spin :spinning="categoryLogs.loading">
        <a-empty v-if="!categoryLogs.rows.length" description="暂无修改记录" />
        <a-timeline v-else>
          <a-timeline-item v-for="log in categoryLogs.rows" :key="log.id">
            <strong>{{ log.operatorName }}</strong> · {{ log.action }} · {{ formatTime(log.createTime) }}
            <div class="doc-sub">{{ log.detail }}</div>
          </a-timeline-item>
        </a-timeline>
      </a-spin>
    </a-modal>

    <!-- 标签管理弹窗 -->
    <a-modal v-model:open="tagModal.open" title="文档标签管理" width="700px" :footer="null" destroy-on-close>
      <div class="toolbar"><div class="toolbar-left"><a-input v-model:value="tagForm.name" placeholder="标签名称" :maxlength="64" style="width: 160px" /><a-input v-model:value="tagForm.color" placeholder="颜色" :maxlength="32" style="width: 100px" /><a-button type="primary" data-testid="doc-tag-save" @click="saveTag">{{ tagForm.id ? '保存修改' : '新增标签' }}</a-button></div></div>
      <a-table row-key="id" size="small" :columns="tagColumns" :data-source="tags" :pagination="false">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'name'"><a-tag :color="record.color || 'blue'">{{ record.name }}</a-tag></template>
          <template v-else-if="column.key === 'actions'">
            <a-button type="link" size="small" @click="editTag(record)">编辑</a-button>
            <a-button type="link" size="small" danger @click="handleDeleteTag(record)">删除</a-button>
          </template>
        </template>
      </a-table>
    </a-modal>

    <!-- 上传/编辑文档弹窗 -->
    <a-modal v-model:open="docModal.open" :title="docModal.id ? '编辑文档' : '上传文档'" :confirm-loading="docModal.saving" width="680px" destroy-on-close @ok="saveDoc">
      <a-form layout="vertical">
        <a-row :gutter="12">
          <a-col :xs="24" :sm="12">
            <a-form-item label="文档标题" required><a-input v-model:value="docForm.title" :maxlength="200" data-testid="doc-title" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="6">
            <a-form-item label="文档分类"><a-select v-model:value="docForm.categoryId" allow-clear placeholder="未分类" :options="categoryOptions" style="width: 100%" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="6">
            <a-form-item label="状态"><a-select v-model:value="docForm.status" :options="docStatusOptions" style="width: 100%" /></a-form-item>
          </a-col>
          <a-col v-if="!docModal.id" :span="24">
            <a-form-item label="选择文件" required>
              <a-upload :file-list="docModal.fileList" :max-count="1" :before-upload="beforeDocUpload" @remove="handleRemoveDocFile">
                <a-button data-testid="doc-pick-file">选择文件</a-button>
              </a-upload>
            </a-form-item>
          </a-col>
          <a-col v-else :span="24">
            <a-form-item label="替换文件（可选）">
              <a-upload :file-list="docModal.fileList" :max-count="1" :before-upload="beforeDocUpload" @remove="handleRemoveDocFile">
                <a-button>选择新文件</a-button>
              </a-upload>
            </a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="标签"><a-select v-model:value="docForm.tagIds" mode="multiple" placeholder="选择标签" :options="tagOptionsForSelect" style="width: 100%" /></a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="文档说明"><a-textarea v-model:value="docForm.description" :rows="2" :maxlength="500" /></a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注"><a-input v-model:value="docForm.remark" :maxlength="500" /></a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 批量转移分类弹窗 -->
    <a-modal v-model:open="moveModal.open" title="批量转移分类" width="420px" destroy-on-close @ok="handleBatchMove">
      <a-form layout="vertical"><a-form-item label="目标分类"><a-select v-model:value="moveModal.categoryId" allow-clear placeholder="未分类" :options="categoryOptions" style="width: 100%" /></a-form-item></a-form>
    </a-modal>

    <!-- 权限管理弹窗 -->
    <a-modal v-model:open="permissionModal.open" :title="`文档权限 - ${permissionModal.doc?.title || ''}`" width="820px" :footer="null" destroy-on-close>
      <div class="toolbar">
        <div class="toolbar-left">
          <a-select v-model:value="permissionForm.subjectType" :options="subjectTypeOptions" style="width: 110px" @change="permissionForm.subjectId = undefined" />
          <a-select v-model:value="permissionForm.subjectId" show-search option-filter-prop="label" placeholder="选择授权对象" :options="subjectOptions" style="width: 220px" />
          <a-checkbox v-model:checked="permissionForm.canView">查看</a-checkbox>
          <a-checkbox v-model:checked="permissionForm.canDownload">下载</a-checkbox>
          <a-checkbox v-model:checked="permissionForm.canEdit">编辑</a-checkbox>
          <a-checkbox v-model:checked="permissionForm.canDelete">删除</a-checkbox>
          <a-checkbox v-model:checked="permissionForm.canShare">分享</a-checkbox>
          <a-button type="primary" data-testid="doc-permission-save" @click="savePermission">保存权限</a-button>
        </div>
      </div>
      <a-table row-key="id" size="small" :columns="permissionColumns" :data-source="permissions" :pagination="false">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'subject'">{{ subjectLabel(record.subjectType) }}：{{ record.subjectName }}</template>
          <template v-else-if="column.key === 'scope'">
            <a-tag v-if="record.canView">查看</a-tag><a-tag v-if="record.canDownload">下载</a-tag><a-tag v-if="record.canEdit">编辑</a-tag><a-tag v-if="record.canDelete">删除</a-tag><a-tag v-if="record.canShare">分享</a-tag>
          </template>
          <template v-else-if="column.key === 'actions'"><a-button type="link" size="small" danger @click="handleDeletePermission(record)">移除</a-button></template>
        </template>
      </a-table>
    </a-modal>

    <!-- 分享管理弹窗 -->
    <a-modal v-model:open="shareModal.open" :title="`文档分享 - ${shareModal.doc?.title || ''}`" width="860px" :footer="null" destroy-on-close>
      <a-form layout="vertical">
        <a-row :gutter="10">
          <a-col :xs="24" :sm="6"><a-form-item label="分享权限"><a-select v-model:value="shareForm.permission" :options="sharePermissionOptions" /></a-form-item></a-col>
          <a-col :xs="24" :sm="7"><a-form-item label="访问密码（可选）"><a-input v-model:value="shareForm.password" :maxlength="64" placeholder="留空无需密码" /></a-form-item></a-col>
          <a-col :xs="24" :sm="7"><a-form-item label="有效期（可选）"><a-date-picker v-model:value="shareForm.expireTime" show-time value-format="YYYY-MM-DDTHH:mm:ss" style="width: 100%" /></a-form-item></a-col>
          <a-col :xs="24" :sm="4"><a-form-item label=" "><a-button type="primary" block data-testid="doc-share-create" @click="createShare">创建分享</a-button></a-form-item></a-col>
        </a-row>
      </a-form>
      <a-table row-key="id" size="small" :columns="shareColumns" :data-source="shares" :pagination="false">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'link'"><a @click="copyShareLink(record)">{{ record.shareUrl }}</a></template>
          <template v-else-if="column.key === 'permission'">{{ record.permission === 'download' ? '可下载' : '仅查看' }}</template>
          <template v-else-if="column.key === 'status'">
            <a-tag v-if="record.status !== 1" color="red">已取消</a-tag>
            <a-tag v-else-if="record.isExpired" color="orange">已过期</a-tag>
            <a-tag v-else color="green">有效</a-tag>
          </template>
          <template v-else-if="column.key === 'expireTime'">{{ record.expireTime ? formatTime(record.expireTime) : '长期' }}</template>
          <template v-else-if="column.key === 'actions'">
            <a-button v-if="record.status === 1" type="link" size="small" danger @click="handleCancelShare(record)">取消分享</a-button>
          </template>
        </template>
      </a-table>
    </a-modal>

    <!-- 在线预览弹窗 -->
    <a-modal v-model:open="previewModal.open" :title="previewModal.title" width="900px" :footer="null" destroy-on-close @cancel="closePreview">
      <a-spin :spinning="previewModal.loading">
        <img v-if="previewModal.kind === 'image'" :src="previewModal.url" style="max-width: 100%" />
        <iframe v-else-if="previewModal.kind === 'pdf'" :src="previewModal.url" style="width: 100%; height: 70vh; border: none" />
        <pre v-else-if="previewModal.kind === 'text'" class="doc-preview-text">{{ previewModal.text }}</pre>
        <a-empty v-else description="该文件类型暂不支持在线预览，请下载后查看" />
      </a-spin>
    </a-modal>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { ReloadOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  batchDeleteDocs, batchDownloadDocs, batchMoveDocs, batchPurgeDocs, batchRestoreDocs, cancelDocShare,
  createDoc, createDocCategory, createDocShare, createDocTag, deleteDoc, deleteDocCategory, deleteDocPermission,
  deleteDocTag, downloadDoc, getDocCategories, getDocCategoryLogs, getDocPermissions, getDocShares, getDocStats,
  getDocTags, getDocs, purgeDoc, restoreDoc, saveDocPermission, updateDoc, updateDocCategory, updateDocTag,
} from '../../../api/doc';
import { getOrgTree, getRoles, getUsers, uploadFile } from '../../../api/system';
import { useUserStore } from '../../../stores/user';
import { useLocaleStore } from '../../../stores/locale';
import { formatTime } from '../../../utils/format';

const userStore = useUserStore();
const localeStore = useLocaleStore();
// 通用翻译函数
const t = (key, fallback = '', params = null) => localeStore.t(key, fallback, params);
// 权限判断
const can = (code) => userStore.hasPermission(code);

// 分类树与选中分类
const categories = ref([]);
const selectedCategoryId = ref(0);
const currentCategory = computed(() => findCategory(categories.value, selectedCategoryId.value));
function findCategory(list, id) {
  for (const item of list) {
    if (item.id === id) return item;
    const found = findCategory(item.children || [], id);
    if (found) return found;
  }
  return null;
}
const categoryTreeData = computed(() => [{ id: 0, name: '全部文档', children: categories.value }]);
const parentTreeData = computed(() => [{ id: 0, name: '顶级分类', children: categories.value }]);
function flattenCategories(list, result = []) {
  for (const item of list || []) {
    result.push({ value: item.id, label: item.name });
    flattenCategories(item.children || [], result);
  }
  return result;
}
const categoryOptions = computed(() => flattenCategories(categories.value));
function handleCategorySelect(keys) {
  const value = Number(keys[0] || 0);
  selectedCategoryId.value = value;
  query.categoryId = value || undefined;
  pagination.current = 1;
  loadDocs();
}

// 标签
const tags = ref([]);
const tagOptions = computed(() => tags.value.map((item) => ({ value: item.id, label: item.name })));
const tagOptionsForSelect = computed(() => tags.value.map((item) => ({ value: item.id, label: item.name })));
const tagColumns = [
  { title: '标签', key: 'name', width: 180 },
  { title: '使用次数', dataIndex: 'useCount', key: 'useCount', width: 100 },
  { title: '颜色', dataIndex: 'color', key: 'color', width: 100 },
  { title: t('common.actions'), key: 'actions', width: 120 },
];
const tagModal = reactive({ open: false });
const tagForm = reactive({ id: null, name: '', color: '' });
function openTagModal() {
  Object.assign(tagForm, { id: null, name: '', color: '' });
  tagModal.open = true;
}
function editTag(record) {
  Object.assign(tagForm, { id: record.id, name: record.name, color: record.color || '' });
}
async function saveTag() {
  if (!String(tagForm.name || '').trim()) {
    message.warning('请输入标签名称');
    return;
  }
  try {
    if (tagForm.id) await updateDocTag(tagForm.id, { name: tagForm.name.trim(), color: tagForm.color.trim() || undefined });
    else await createDocTag({ name: tagForm.name.trim(), color: tagForm.color.trim() || undefined });
    message.success(tagForm.id ? '修改成功' : '新增成功');
    Object.assign(tagForm, { id: null, name: '', color: '' });
    await loadTags();
    loadDocs();
  } catch {}
}
function handleDeleteTag(record) {
  Modal.confirm({
    title: `确认删除标签「${record.name}」？`, okText: '删除', okType: 'danger', cancelText: '取消',
    async onOk() { await deleteDocTag(record.id); message.success('删除成功'); await loadTags(); loadDocs(); },
  });
}

// 统计
const stats = reactive({ totalCount: 0, totalSize: 0, todayUploads: 0, todayVisits: 0, shareCount: 0, recycleCount: 0, byType: [], byCategory: [] });
async function loadStats() {
  try {
    const data = await getDocStats();
    Object.assign(stats, {
      totalCount: data?.totalCount || 0, totalSize: data?.totalSize || 0, todayUploads: data?.todayUploads || 0,
      todayVisits: data?.todayVisits || 0, shareCount: data?.shareCount || 0, recycleCount: data?.recycleCount || 0,
      byType: data?.byType || [], byCategory: data?.byCategory || [],
    });
  } catch {}
}

// 文档列表状态
const query = reactive({ keyword: '', categoryId: undefined, tagId: undefined, status: undefined, fileType: undefined, recycle: false });
const rows = ref([]);
const loading = ref(false);
const viewMode = ref('list');
const viewModeOptions = [{ value: 'list', label: '列表' }, { value: 'card', label: '卡片' }];
const selectedRowKeys = ref([]);
const pagination = reactive({ current: 1, pageSize: 10, total: 0 });
const docStatusOptions = [{ value: 1, label: '已发布' }, { value: 0, label: '草稿' }];
const typeOptions = [
  { value: 'office', label: '办公' }, { value: 'excel', label: 'Excel' }, { value: 'ppt', label: 'PPT' },
  { value: 'image', label: '图片' }, { value: 'pdf', label: 'PDF' }, { value: 'media', label: '影音' }, { value: 'other', label: '其他' },
];
const columns = [
  { title: '文档', key: 'title', width: 250 },
  { title: '分类', key: 'category', width: 100 },
  { title: '标签', key: 'tags', width: 150 },
  { title: '类型', key: 'fileType', width: 80 },
  { title: '大小', key: 'fileSize', width: 90 },
  { title: t('common.status'), key: 'status', width: 85 },
  { title: '上传人', dataIndex: 'uploaderName', key: 'uploaderName', width: 90 },
  { title: '上传时间', key: 'createTime', width: 160 },
  { title: t('common.actions'), key: 'actions', width: 250, fixed: 'right' },
];

async function loadCategories() {
  try { categories.value = (await getDocCategories()) || []; } catch { categories.value = []; }
}
async function loadTags() {
  try { tags.value = (await getDocTags()) || []; } catch { tags.value = []; }
}
async function loadDocs() {
  loading.value = true;
  try {
    const data = await getDocs({
      pageIndex: pagination.current, pageSize: pagination.pageSize,
      keyword: query.keyword.trim() || undefined, categoryId: query.categoryId || undefined,
      tagId: query.tagId, status: query.status, fileType: query.fileType, recycle: query.recycle,
    });
    rows.value = data?.items || [];
    pagination.total = data?.total || 0;
    selectedRowKeys.value = selectedRowKeys.value.filter((id) => rows.value.some((row) => row.id === id));
  } catch { rows.value = []; pagination.total = 0; } finally { loading.value = false; }
}
function handleSearch() { pagination.current = 1; loadDocs(); }
function handleReset() {
  Object.assign(query, { keyword: '', tagId: undefined, status: undefined, fileType: undefined });
  pagination.current = 1;
  loadDocs();
}
function handleRecycleChange() {
  selectedRowKeys.value = [];
  pagination.current = 1;
  loadDocs();
}
function handlePageChange(page, pageSize) { pagination.current = page; pagination.pageSize = pageSize; loadDocs(); }
function handleSelectionChange(keys) { selectedRowKeys.value = keys; }
function formatSize(size) {
  if (!size) return '0 B';
  if (size < 1024) return `${size} B`;
  if (size < 1024 * 1024) return `${(size / 1024).toFixed(1)} KB`;
  return `${(size / 1024 / 1024).toFixed(2)} MB`;
}
function typeLabel(type) {
  return { office: '办公', excel: 'Excel', ppt: 'PPT', image: '图片', pdf: 'PDF', media: '影音', other: '其他' }[type] || '其他';
}

// 分类弹窗与修改记录
const categoryModal = reactive({ open: false, saving: false, id: null, parentId: 0, name: '', code: '', color: '', sortNo: 0, description: '' });
function openCategoryModal(record) {
  if (record) {
    Object.assign(categoryModal, {
      open: true, id: record.id, parentId: record.parentId || 0, name: record.name || '', code: record.code || '',
      color: record.color || '', sortNo: record.sortNo || 0, description: record.description || '',
    });
  } else {
    Object.assign(categoryModal, { open: true, id: null, parentId: selectedCategoryId.value || 0, name: '', code: '', color: '#1677ff', sortNo: 0, description: '' });
  }
}
async function saveCategory() {
  if (!String(categoryModal.name || '').trim() || !String(categoryModal.code || '').trim()) {
    message.warning('请填写分类名称和编码');
    return;
  }
  categoryModal.saving = true;
  const payload = {
    parentId: categoryModal.parentId || 0, name: categoryModal.name.trim(), code: categoryModal.code.trim(),
    color: categoryModal.color?.trim() || undefined, sortNo: categoryModal.sortNo || 0, description: categoryModal.description?.trim() || undefined,
  };
  try {
    if (categoryModal.id) await updateDocCategory(categoryModal.id, payload);
    else await createDocCategory(payload);
    message.success(categoryModal.id ? '修改成功' : '新增成功');
    categoryModal.open = false;
    await loadCategories();
    loadDocs();
  } catch {} finally { categoryModal.saving = false; }
}
const categoryLogs = reactive({ open: false, loading: false, rows: [] });
async function openCategoryLogs() {
  if (!selectedCategoryId.value) return;
  categoryLogs.open = true;
  categoryLogs.loading = true;
  try { categoryLogs.rows = (await getDocCategoryLogs(selectedCategoryId.value)) || []; } catch { categoryLogs.rows = []; } finally { categoryLogs.loading = false; }
}

// 文档上传与编辑
const docModal = reactive({ open: false, saving: false, id: null, fileList: [] });
const docForm = reactive({ title: '', description: '', categoryId: undefined, status: 1, tagIds: [], remark: '' });
function openDocModal(record) {
  Object.assign(docForm, {
    title: record?.title || '', description: record?.description || '', categoryId: record?.categoryId ?? (selectedCategoryId.value || undefined),
    status: record?.status ?? 1, tagIds: (record?.tags || []).map((tag) => tag.id), remark: record?.remark || '',
  });
  docModal.id = record?.id || null;
  docModal.fileList = [];
  docModal.open = true;
}
function beforeDocUpload(file) {
  docModal.fileList = [{ uid: file.uid, name: file.name, status: 'done', originFileObj: file }];
  return false;
}
function handleRemoveDocFile() { docModal.fileList = []; }
async function saveDoc() {
  if (!String(docForm.title || '').trim()) { message.warning('请输入文档标题'); return; }
  if (!docModal.id && !docModal.fileList.length) { message.warning('请选择要上传的文件'); return; }
  docModal.saving = true;
  try {
    let fileId;
    if (docModal.fileList.length) {
      const file = docModal.fileList[0].originFileObj || docModal.fileList[0];
      const uploaded = await uploadFile(file);
      fileId = uploaded?.id;
      if (!fileId) throw new Error('文件上传失败');
    }
    const payload = {
      title: docForm.title.trim(), description: docForm.description.trim() || undefined,
      categoryId: docForm.categoryId || undefined, fileId, status: docForm.status,
      tagIds: docForm.tagIds || [], remark: docForm.remark.trim() || undefined,
    };
    if (docModal.id) await updateDoc(docModal.id, payload);
    else await createDoc(payload);
    message.success(docModal.id ? '修改成功' : '上传成功');
    docModal.open = false;
    loadDocs();
    loadStats();
    loadTags();
  } catch {} finally { docModal.saving = false; }
}

// 单文档操作
function handleDelete(record) {
  Modal.confirm({
    title: `确认将文档「${record.title}」移入回收站？`, okText: '删除', okType: 'danger', cancelText: '取消',
    async onOk() { await deleteDoc(record.id); message.success('已移入回收站'); loadDocs(); loadStats(); },
  });
}
function handleRestore(record) {
  Modal.confirm({
    title: `确认恢复文档「${record.title}」？`, okText: '恢复', cancelText: '取消',
    async onOk() { await restoreDoc(record.id); message.success('已恢复'); loadDocs(); loadStats(); },
  });
}
function handlePurge(record) {
  Modal.confirm({
    title: `确认彻底删除文档「${record.title}」？此操作不可恢复。`, okText: '彻底删除', okType: 'danger', cancelText: '取消',
    async onOk() { await purgeDoc(record.id); message.success('已彻底删除'); loadDocs(); loadStats(); },
  });
}
async function handleDownload(record) {
  try {
    const blob = await downloadDoc(record.id);
    triggerBlobDownload(blob, `${record.title}${record.extension || ''}`);
    loadStats();
  } catch {}
}
function triggerBlobDownload(blob, fileName) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  URL.revokeObjectURL(url);
}
async function handleBatchDownload() {
  if (!selectedRowKeys.value.length) return;
  try {
    const blob = await batchDownloadDocs(selectedRowKeys.value);
    triggerBlobDownload(blob, `documents-${Date.now()}.zip`);
    loadStats();
  } catch {}
}
function handleBatchDelete() {
  if (!selectedRowKeys.value.length) return;
  Modal.confirm({
    title: `确认将选中的 ${selectedRowKeys.value.length} 个文档移入回收站？`, okText: '删除', okType: 'danger', cancelText: '取消',
    async onOk() { await batchDeleteDocs(selectedRowKeys.value); message.success('删除成功'); selectedRowKeys.value = []; loadDocs(); loadStats(); },
  });
}
function handleBatchRestore() {
  if (!selectedRowKeys.value.length) return;
  Modal.confirm({
    title: `确认恢复选中的 ${selectedRowKeys.value.length} 个文档？`, okText: '恢复', cancelText: '取消',
    async onOk() { await batchRestoreDocs(selectedRowKeys.value); message.success('恢复成功'); selectedRowKeys.value = []; loadDocs(); loadStats(); },
  });
}
function handleBatchPurge() {
  if (!selectedRowKeys.value.length) return;
  Modal.confirm({
    title: `确认彻底删除选中的 ${selectedRowKeys.value.length} 个文档？此操作不可恢复。`, okText: '彻底删除', okType: 'danger', cancelText: '取消',
    async onOk() { await batchPurgeDocs(selectedRowKeys.value); message.success('删除成功'); selectedRowKeys.value = []; loadDocs(); loadStats(); },
  });
}
const moveModal = reactive({ open: false, categoryId: undefined });
async function handleBatchMove() {
  await batchMoveDocs(selectedRowKeys.value, moveModal.categoryId || null);
  message.success('转移成功');
  moveModal.open = false;
  selectedRowKeys.value = [];
  loadDocs();
}

// 权限管理
const permissionModal = reactive({ open: false, doc: null });
const permissions = ref([]);
const permissionForm = reactive({ subjectType: 'user', subjectId: undefined, canView: true, canDownload: true, canEdit: false, canDelete: false, canShare: false });
const subjectTypeOptions = [{ value: 'user', label: '用户' }, { value: 'role', label: '角色' }, { value: 'org', label: '机构' }];
const subjectCache = reactive({ user: [], role: [], org: [] });
const subjectOptions = computed(() => subjectCache[permissionForm.subjectType] || []);
const permissionColumns = [
  { title: '授权对象', key: 'subject' },
  { title: '权限范围', key: 'scope' },
  { title: t('common.actions'), key: 'actions', width: 90 },
];
function subjectLabel(type) { return { user: '用户', role: '角色', org: '机构' }[type] || type; }
async function loadSubjectOptions() {
  if (!subjectCache.user.length) {
    try { subjectCache.user = ((await getUsers({ pageIndex: 1, pageSize: 500 }))?.items || []).map((item) => ({ value: item.id, label: `${item.name || item.account}（${item.account}）` })); } catch {}
  }
  if (!subjectCache.role.length) {
    try { subjectCache.role = ((await getRoles({ pageIndex: 1, pageSize: 200 }))?.items || []).map((item) => ({ value: item.id, label: item.name })); } catch {}
  }
  if (!subjectCache.org.length) {
    try {
      const tree = (await getOrgTree()) || [];
      const flat = [];
      const walk = (nodes) => (nodes || []).forEach((node) => { flat.push({ value: node.id, label: node.name }); walk(node.children); });
      walk(tree);
      subjectCache.org = flat;
    } catch {}
  }
}
async function openPermissionModal(record) {
  permissionModal.doc = record;
  permissionModal.open = true;
  Object.assign(permissionForm, { subjectType: 'user', subjectId: undefined, canView: true, canDownload: true, canEdit: false, canDelete: false, canShare: false });
  await loadSubjectOptions();
  await loadPermissions();
}
async function loadPermissions() {
  if (!permissionModal.doc) return;
  try { permissions.value = (await getDocPermissions(permissionModal.doc.id)) || []; } catch { permissions.value = []; }
}
async function savePermission() {
  if (!permissionForm.subjectId) { message.warning('请选择授权对象'); return; }
  await saveDocPermission(permissionModal.doc.id, { ...permissionForm });
  message.success('保存成功');
  await loadPermissions();
  loadDocs();
}
function handleDeletePermission(record) {
  Modal.confirm({
    title: '确认移除该权限项？', okText: '移除', okType: 'danger', cancelText: '取消',
    async onOk() { await deleteDocPermission(record.id); message.success('已移除'); await loadPermissions(); loadDocs(); },
  });
}

// 分享管理
const shareModal = reactive({ open: false, doc: null });
const shares = ref([]);
const shareForm = reactive({ permission: 'view', password: '', expireTime: undefined });
const sharePermissionOptions = [{ value: 'view', label: '仅查看' }, { value: 'download', label: '可下载' }];
const shareColumns = [
  { title: '分享链接', key: 'link' },
  { title: '权限', key: 'permission', width: 90 },
  { title: '状态', key: 'status', width: 90 },
  { title: '有效期', key: 'expireTime', width: 160 },
  { title: '访问次数', dataIndex: 'accessCount', key: 'accessCount', width: 90 },
  { title: t('common.actions'), key: 'actions', width: 90 },
];
async function openShareModal(record) {
  shareModal.doc = record;
  shareModal.open = true;
  Object.assign(shareForm, { permission: 'view', password: '', expireTime: undefined });
  await loadShares();
}
async function loadShares() {
  if (!shareModal.doc) return;
  try { shares.value = (await getDocShares(shareModal.doc.id)) || []; } catch { shares.value = []; }
}
async function createShare() {
  const created = await createDocShare(shareModal.doc.id, {
    permission: shareForm.permission, password: shareForm.password.trim() || undefined,
    expireTime: shareForm.expireTime || undefined,
  });
  message.success('分享创建成功');
  Object.assign(shareForm, { password: '', expireTime: undefined });
  await loadShares();
  loadStats();
  if (created?.shareUrl) copyText(`${window.location.origin}${created.shareUrl}`);
}
function copyShareLink(record) { copyText(`${window.location.origin}${record.shareUrl}`); }
function copyText(text) {
  if (navigator.clipboard?.writeText) {
    navigator.clipboard.writeText(text).then(() => message.success('链接已复制')).catch(() => message.info(text));
  } else {
    message.info(text);
  }
}
function handleCancelShare(record) {
  Modal.confirm({
    title: '确认取消该分享？取消后链接立即失效。', okText: '取消分享', okType: 'danger', cancelText: '返回',
    async onOk() { await cancelDocShare(record.id); message.success('已取消'); await loadShares(); loadStats(); },
  });
}

// 预览
const previewModal = reactive({ open: false, loading: false, title: '', kind: 'unsupported', url: '', text: '' });
async function openPreview(record) {
  Object.assign(previewModal, { open: true, loading: true, title: record.title, kind: 'unsupported', url: '', text: '' });
  try {
    const blob = await downloadDoc(record.id);
    const ext = (record.extension || '').toLowerCase();
    if (['.png', '.jpg', '.jpeg', '.gif', '.bmp', '.webp'].includes(ext)) {
      previewModal.kind = 'image';
      previewModal.url = URL.createObjectURL(blob);
    } else if (ext === '.pdf') {
      previewModal.kind = 'pdf';
      previewModal.url = URL.createObjectURL(blob);
    } else if (['.txt', '.md', '.csv', '.json', '.xml', '.log'].includes(ext)) {
      previewModal.kind = 'text';
      previewModal.text = await blob.text();
    }
    loadStats();
  } catch {} finally { previewModal.loading = false; }
}
function closePreview() {
  if (previewModal.url) URL.revokeObjectURL(previewModal.url);
  previewModal.url = '';
}

onMounted(() => {
  loadCategories();
  loadTags();
  loadStats();
  loadDocs();
});
</script>

<style scoped>
.stat-row { margin-bottom: 10px; }
.stat-card { background: #fafafa; border: 1px solid #f0f0f0; border-radius: 8px; padding: 10px; text-align: center; }
.stat-value { font-size: 20px; font-weight: 600; color: #1677ff; }
.stat-label { font-size: 12px; color: #8c8c8c; margin-top: 2px; }
.dist-row { margin-bottom: 10px; }
.toolbar-right { margin-left: auto; display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
.batch-bar { display: flex; align-items: center; gap: 12px; padding: 8px 10px; margin-bottom: 8px; background: #e6f4ff; border-radius: 6px; flex-wrap: wrap; }
.doc-title-link { font-weight: 500; }
.doc-sub { font-size: 12px; color: #8c8c8c; }
.doc-pager { margin-top: 12px; text-align: right; }
.doc-card-head { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
.doc-card-title { font-weight: 600; cursor: pointer; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.doc-card-tags { margin: 8px 0; min-height: 24px; }
.doc-card-actions { display: flex; flex-wrap: wrap; gap: 6px; }
.doc-preview-text { max-height: 70vh; overflow: auto; white-space: pre-wrap; word-break: break-all; }
@media (max-width: 768px) {
  .toolbar-right { margin-left: 0; width: 100%; }
}
</style>
