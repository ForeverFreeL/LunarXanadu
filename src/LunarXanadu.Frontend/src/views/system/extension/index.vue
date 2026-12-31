<!--
  页面说明：平台扩展能力管理页（system/extension），通过四个标签页集中维护租户、套餐、插件与集成配置。
  对应后端：ExtensionsController（以及集成配置相关的 EcosystemController、菜单接口 getMenuTree）。
  核心流程：① 租户管理：按名称/编码查询租户并维护租户名称、编码、套餐、状态、备注；
  ② 租户套餐：维护套餐名称、编码、说明及可访问菜单树；③ 插件管理：列表开关启停插件；
  ④ 集成配置：按名称/Provider 与分类筛选对象存储、消息队列、Elasticsearch 配置，
  编辑时按分类动态渲染不同连接字段并序列化为 configJson 保存。页面加载时并行拉取全部标签页数据。
-->
<template>
  <div data-testid="extension-page">
    <a-card class="page-card" :bordered="false">
      <!-- 四个扩展管理标签页：租户、套餐、插件、集成配置，切换时保留各页已加载数据 -->
      <a-tabs v-model:activeKey="activeKey">
        <a-tab-pane key="tenant" tab="租户管理">
          <!-- 租户查询工具栏：左侧名称/编码关键字过滤，新增租户按钮位于表格工具栏左侧 -->
          <div class="toolbar">
            <div class="toolbar-left">
              <a-input v-model:value="tenantQuery.keyword" placeholder="租户名称 / 编码" allow-clear style="width: 220px" @press-enter="loadTenants" />
              <a-button type="primary" @click="loadTenants"><template #icon><SearchOutlined /></template>查询</a-button>
            </div>
          </div>
          <!-- 租户列表表格：展示租户名称/编码/套餐/状态/到期时间/备注及编辑、删除操作，工具栏左侧提供新增租户 -->
          <app-data-table @refresh="loadTenants" row-key="id" :data-source="tenants" :columns="tenantColumns" :loading="loading" size="small">
            <template #toolbar-buttons>
              <a-button type="primary" data-testid="tenant-create" @click="openTenant()"><template #icon><PlusOutlined /></template>新增租户</a-button>
            </template>
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'"><a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag></template>
              <template v-else-if="column.key === 'independentDatabase'">
                <a-tag v-if="record.independentDatabase" color="green">独立库</a-tag>
                <a-tag v-else color="default">共享库</a-tag>
                <div v-if="record.independentDatabase" class="tip">{{ record.databaseType || 'Sqlite' }}<span v-if="record.databasePath"> · {{ record.databasePath }}</span></div>
              </template>
              <template v-else-if="column.key === 'redisMode'">
                <a-tag :color="record.dedicatedRedis ? 'blue' : 'default'">{{ record.dedicatedRedis ? '独立 Redis' : '共享缓存' }}</a-tag>
              </template>
              <template v-else-if="column.key === 'expireTime'">{{ formatTime(record.expireTime) }}</template>
              <template v-else-if="column.key === 'actions'">
                <a-button type="link" size="small" @click="openTenant(record)">编辑</a-button>
                <a-button
                  type="link"
                  size="small"
                  data-testid="tenant-db-config"
                  @click="openDatabaseConfig(record)"
                >
                  数据库配置
                </a-button>
                <a-button
                  type="link"
                  size="small"
                  data-testid="tenant-redis-config"
                  @click="openRedisConfig(record)"
                >
                  缓存配置
                </a-button>
                <a-button
                  v-if="record.independentDatabase"
                  type="link"
                  size="small"
                  danger
                  data-testid="tenant-db-disable"
                  @click="handleDisableTenantDatabase(record)"
                >
                  关闭独立库
                </a-button>
                <a-button type="link" size="small" danger @click="removeTenant(record)">删除</a-button>
              </template>
            </template>
          </app-data-table>
        </a-tab-pane>

        <a-tab-pane key="package" tab="租户套餐">
          <!-- 套餐提示区：说明套餐仅标记授权范围，新增套餐按钮位于表格工具栏左侧 -->
          <div class="toolbar">
            <span class="tip">套餐用于标记租户授权范围（当前提供管理基础，字段级隔离待后续）</span>
          </div>
          <!-- 套餐列表表格：展示套餐名称、编码、说明、状态及编辑/删除操作，工具栏左侧提供新增套餐 -->
          <app-data-table @refresh="loadPackages" row-key="id" :data-source="packages" :columns="packageColumns" size="small">
            <template #toolbar-buttons>
              <a-button type="primary" data-testid="package-create" @click="openPackage()"><template #icon><PlusOutlined /></template>新增套餐</a-button>
            </template>
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'"><a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag></template>
              <template v-else-if="column.key === 'actions'">
                <a-button type="link" size="small" @click="openPackage(record)">编辑</a-button>
                <a-button type="link" size="small" danger @click="removePackage(record)">删除</a-button>
              </template>
            </template>
          </app-data-table>
        </a-tab-pane>

        <a-tab-pane key="plugin" tab="插件管理">
          <!-- 插件列表：开关列直接调用 handleTogglePlugin 启停对应插件 -->
          <app-data-table @refresh="loadPlugins" row-key="id" :data-source="plugins" :columns="pluginColumns" size="small">
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'enabled'">
                <a-switch :checked="record.enabled" @change="(checked) => handleTogglePlugin(record, checked)" />
              </template>
            </template>
          </app-data-table>
        </a-tab-pane>

        <a-tab-pane key="integration" tab="集成配置">
          <!-- 集成配置工具栏：按名称/Provider 关键字与分类筛选，新增配置按钮位于表格工具栏左侧 -->
          <div class="toolbar">
            <div class="toolbar-left">
              <a-input v-model:value="integrationQuery.keyword" placeholder="名称 / Provider" allow-clear style="width: 220px" @press-enter="loadIntegrations" />
              <a-select v-model:value="integrationQuery.category" placeholder="分类" allow-clear style="width: 150px" :options="categoryOptions" />
              <a-button type="primary" @click="loadIntegrations"><template #icon><SearchOutlined /></template>查询</a-button>
            </div>
          </div>
          <!-- 集成配置表格：分类列翻译为中文标签，操作列提供编辑与删除，工具栏左侧提供新增配置 -->
          <app-data-table @refresh="loadIntegrations" row-key="id" :data-source="integrations" :columns="integrationColumns" :loading="loading" size="small">
            <template #toolbar-buttons>
              <a-button type="primary" data-testid="integration-create" @click="openIntegration()"><template #icon><PlusOutlined /></template>新增配置</a-button>
            </template>
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'category'"><a-tag>{{ categoryLabel(record.category) }}</a-tag></template>
              <template v-else-if="column.key === 'status'"><a-tag :color="record.status === 1 ? 'green' : 'red'">{{ record.status === 1 ? '启用' : '禁用' }}</a-tag></template>
              <template v-else-if="column.key === 'actions'">
                <a-button type="link" size="small" @click="openIntegration(record)">编辑</a-button>
                <a-button type="link" size="small" danger @click="removeIntegration(record)">删除</a-button>
              </template>
            </template>
          </app-data-table>
        </a-tab-pane>
      </a-tabs>
    </a-card>

    <!-- 租户数据库配置弹窗：选择 SQLite/MySQL/PostgreSQL/SQLServer，填写连接参数后可测试连接并一键初始化基础表 -->
    <a-modal
      v-model:open="dbModal.open"
      :title="`数据库配置：${dbModal.tenant?.name || ''}`"
      :width="760"
      :confirm-loading="dbModal.saving"
      ok-text="保存并初始化基础表"
      cancel-text="取消"
      data-testid="tenant-db-modal"
      @ok="handleSaveTenantDatabase"
    >
      <a-alert
        v-if="dbModal.result"
        :type="dbModal.resultSuccess ? 'success' : 'error'"
        show-icon
        :message="dbModal.result"
        style="margin-bottom: 12px"
        data-testid="tenant-db-test-result"
      />
      <a-alert
        v-if="dbModal.tenant?.independentDatabase"
        type="info"
        show-icon
        message="该租户已配置独立数据库；重新保存并初始化会执行增量迁移并补齐基础表，不会清空已有业务数据。"
        style="margin-bottom: 12px"
      />
      <a-form layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12">
            <a-form-item label="数据库类型" required>
              <a-select v-model:value="dbModal.form.databaseType" :options="databaseTypeOptions" data-testid="tenant-db-type" />
            </a-form-item>
          </a-col>
          <a-col v-if="dbModal.form.databaseType === 'Sqlite'" :span="24">
            <a-form-item label="SQLite 文件路径">
              <div class="tip">SQLite 将自动在租户库根目录下创建 Data/tenants/tenant_{租户ID}_{编码}.db，无需手工填写路径。</div>
            </a-form-item>
          </a-col>
          <template v-else>
            <a-col :xs="24" :sm="12">
              <a-form-item label="主机地址" required>
                <a-input v-model:value="dbModal.form.host" placeholder="例如 127.0.0.1 或 db.example.com" data-testid="tenant-db-host" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12">
              <a-form-item label="端口">
                <a-input-number v-model:value="dbModal.form.port" :min="1" :max="65535" style="width: 100%" :placeholder="dbDefaultPort" data-testid="tenant-db-port" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12">
              <a-form-item label="数据库名称" required>
                <a-input v-model:value="dbModal.form.databaseName" placeholder="目标数据库名称" data-testid="tenant-db-name" />
              </a-form-item>
            </a-col>
            <a-col v-if="dbModal.form.databaseType !== 'MySql'" :xs="24" :sm="12">
              <a-form-item label="Schema（可选）">
                <a-input v-model:value="dbModal.form.schema" :placeholder="dbModal.form.databaseType === 'PostgreSQL' ? '默认 public' : '默认 dbo'" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12">
              <a-form-item label="用户名" required>
                <a-input v-model:value="dbModal.form.username" placeholder="数据库账号" data-testid="tenant-db-user" />
              </a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12">
              <a-form-item label="密码" required>
                <a-input-password v-model:value="dbModal.form.password" placeholder="数据库密码（加密保存，不返回前端）" data-testid="tenant-db-password" />
              </a-form-item>
            </a-col>
          </template>
        </a-row>
        <a-button :loading="dbModal.testing" data-testid="tenant-db-test" @click="handleTestTenantDatabase">测试连接</a-button>
      </a-form>
    </a-modal>

    <!-- 租户缓存配置弹窗：可选择平台共享缓存（按租户键前缀隔离）或独立 Redis 连接串 -->
    <a-modal
      v-model:open="redisModal.open"
      :title="`缓存配置：${redisModal.tenant?.name || ''}`"
      :width="620"
      :confirm-loading="redisModal.saving"
      ok-text="保存缓存配置"
      cancel-text="取消"
      data-testid="tenant-redis-modal"
      @ok="handleSaveTenantRedis"
    >
      <a-alert
        v-if="redisModal.result"
        :type="redisModal.resultSuccess ? 'success' : 'error'"
        show-icon
        :message="redisModal.result"
        style="margin-bottom: 12px"
        data-testid="tenant-redis-test-result"
      />
      <a-form layout="vertical">
        <a-form-item label="缓存模式" required>
          <a-radio-group v-model:value="redisModal.form.redisMode" data-testid="tenant-redis-mode">
            <a-radio-button value="shared">平台共享缓存</a-radio-button>
            <a-radio-button value="dedicated">独立 Redis</a-radio-button>
          </a-radio-group>
        </a-form-item>
        <div v-if="redisModal.form.redisMode === 'shared'" class="tip">
          使用系统统一缓存（全局配置 Memory 或 Redis），不同租户的缓存键会自动加 tenant:{租户ID}: 前缀隔离。
        </div>
        <template v-else>
          <a-form-item label="Redis 连接串" required>
            <a-input-password
              v-model:value="redisModal.form.redisConfiguration"
              placeholder="例如 127.0.0.1:6379,password=xxx,defaultDatabase=1"
              data-testid="tenant-redis-connection"
            />
          </a-form-item>
          <div class="tip">连接串会加密保存，任何接口不返回明文；修改已有独立 Redis 配置时请重新填写完整连接串。</div>
        </template>
        <a-button :loading="redisModal.testing" data-testid="tenant-redis-test" @click="handleTestTenantRedis">
          测试缓存连接
        </a-button>
      </a-form>
    </a-modal>

    <!-- 租户新增/编辑弹窗：宽度加宽至 1160px 并使用响应式栅格，套餐下拉复用已加载的 packages 列表，可清空表示不绑定套餐 -->
    <a-modal v-model:open="tenantModal.open" :title="tenantModal.id ? '编辑租户' : '新增租户'" :width="1160" :confirm-loading="tenantModal.saving" destroy-on-close @ok="saveTenant"
      wrap-class-name="lx-form-modal"
    >
      <a-form :model="tenantForm" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="租户名称" required><a-input v-model:value="tenantForm.name" data-testid="tenant-name" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="租户编码" required><a-input v-model:value="tenantForm.code" data-testid="tenant-code" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="套餐"><a-select v-model:value="tenantForm.packageId" allow-clear :options="packages.map(p => ({ value: p.id, label: p.name }))" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态"><a-select v-model:value="tenantForm.status" :options="statusOptions" /></a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="备注"><a-input v-model:value="tenantForm.remark" /></a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 套餐新增/编辑弹窗：宽度加宽至 1160px 并使用响应式栅格；授权菜单使用可勾选的多选树，选项来自菜单树转换后的 menuTreeData，
         已选菜单只展示前 6 项，其余折叠为“+N 项菜单”，避免菜单较多时弹窗被标签撑得过高 -->
    <a-modal v-model:open="packageModal.open" :title="packageModal.id ? '编辑套餐' : '新增套餐'" :width="1160" :confirm-loading="packageModal.saving" destroy-on-close @ok="savePackage"
      wrap-class-name="lx-form-modal"
    >
      <a-form :model="packageForm" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="套餐名称" required><a-input v-model:value="packageForm.name" data-testid="package-name" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="套餐编码" required><a-input v-model:value="packageForm.code" data-testid="package-code" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态"><a-select v-model:value="packageForm.status" :options="statusOptions" /></a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="说明"><a-textarea v-model:value="packageForm.description" :rows="3" /></a-form-item>
          </a-col>
          <a-col :span="24">
            <a-form-item label="授权菜单">
              <a-tree-select
                v-model:value="packageForm.menuIds"
                :tree-data="menuTreeData"
                multiple
                tree-checkable
                allow-clear
                :max-tag-count="6"
                :max-tag-placeholder="formatMenuTagPlaceholder"
                placeholder="选择套餐可访问的菜单"
                style="width: 100%"
              />
            </a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>

    <!-- 集成配置弹窗：宽度加宽至 1160px 并使用响应式栅格，按分类（storage/mq/elasticsearch）动态切换 Provider 选项与连接参数字段，保存时序列化为 configJson -->
    <a-modal v-model:open="integrationModal.open" :title="integrationModal.id ? '编辑集成配置' : '新增集成配置'" :confirm-loading="integrationModal.saving" :width="1160" destroy-on-close @ok="saveIntegration"
      wrap-class-name="lx-form-modal"
    >
      <a-form :model="integrationForm" layout="vertical">
        <a-row :gutter="[16, 0]">
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="配置名称" required><a-input v-model:value="integrationForm.name" data-testid="integration-name" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="分类" required><a-select v-model:value="integrationForm.category" :options="categoryOptions" data-testid="integration-category" /></a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="Provider" required>
              <a-select
                v-if="integrationForm.category === 'storage'"
                v-model:value="integrationForm.provider"
                :options="[{ value: 'local', label: 'Local 本地存储' }, { value: 'minio', label: 'MinIO' }, { value: 's3', label: 'S3 兼容' }, { value: 'oss', label: '阿里云 OSS（S3兼容端点）' }, { value: 'cos', label: '腾讯云 COS（S3兼容端点）' }]"
              />
              <a-select
                v-else-if="integrationForm.category === 'mq'"
                v-model:value="integrationForm.provider"
                :options="[{ value: 'rabbitmq', label: 'RabbitMQ' }]"
              />
              <a-select
                v-else
                v-model:value="integrationForm.provider"
                :options="[{ value: 'http', label: 'Elasticsearch HTTP REST' }]"
              />
            </a-form-item>
          </a-col>
          <a-col :xs="24" :sm="12" :md="8" :lg="6">
            <a-form-item label="状态"><a-select v-model:value="integrationForm.status" :options="statusOptions" /></a-form-item>
          </a-col>
          <template v-if="integrationForm.category === 'storage'">
            <a-col v-if="integrationForm.provider !== 'local'" :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="Endpoint"><a-input v-model:value="integrationForm.endpoint" placeholder="http://localhost:9000" /></a-form-item>
            </a-col>
            <a-col v-if="integrationForm.provider !== 'local'" :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="AccessKey"><a-input v-model:value="integrationForm.accessKey" /></a-form-item>
            </a-col>
            <a-col v-if="integrationForm.provider !== 'local'" :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="SecretKey"><a-input-password v-model:value="integrationForm.secretKey" /></a-form-item>
            </a-col>
            <a-col v-if="integrationForm.provider !== 'local'" :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="Bucket"><a-input v-model:value="integrationForm.bucket" /></a-form-item>
            </a-col>
            <a-col v-if="integrationForm.provider !== 'local'" :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="使用 SSL"><a-switch v-model:checked="integrationForm.useSsl" /></a-form-item>
            </a-col>
          </template>
          <template v-else-if="integrationForm.category === 'mq'">
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="Host"><a-input v-model:value="integrationForm.mqHost" placeholder="localhost" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="Port"><a-input-number v-model:value="integrationForm.mqPort" :min="1" :max="65535" style="width: 100%" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="用户名"><a-input v-model:value="integrationForm.mqUserName" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="密码"><a-input-password v-model:value="integrationForm.mqPassword" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="VirtualHost"><a-input v-model:value="integrationForm.mqVirtualHost" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="Exchange"><a-input v-model:value="integrationForm.mqExchange" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="Queue"><a-input v-model:value="integrationForm.mqQueue" /></a-form-item>
            </a-col>
          </template>
          <template v-else>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="Elasticsearch URL"><a-input v-model:value="integrationForm.esUrl" placeholder="http://localhost:9200" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="索引"><a-input v-model:value="integrationForm.esIndex" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="用户名"><a-input v-model:value="integrationForm.esUserName" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="密码"><a-input-password v-model:value="integrationForm.esPassword" /></a-form-item>
            </a-col>
            <a-col :xs="24" :sm="12" :md="8" :lg="6">
              <a-form-item label="ApiKey"><a-input v-model:value="integrationForm.esApiKey" /></a-form-item>
            </a-col>
          </template>
          <a-col :span="24">
            <a-form-item label="备注"><a-input v-model:value="integrationForm.remark" /></a-form-item>
          </a-col>
        </a-row>
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { computed, onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import { PlusOutlined, SearchOutlined } from '@ant-design/icons-vue';
import {
  createIntegration, createTenant, createTenantPackage, deleteIntegration, deleteTenant,
  deleteTenantPackage, disableTenantDatabase, getIntegrations, getPlugins, getTenantPackages, getTenants,
  initTenantDatabase, saveTenantRedisConfig, testTenantDatabase, testTenantRedis, togglePlugin,
  updateIntegration, updateTenant, updateTenantPackage,
} from '../../../api/operations';
import { getMenuTree } from '../../../api/system';
import { formatTime } from '../../../utils/format';
import { useDictOptions } from '../../../composables/useDictOptions.js';

// 递归将后端菜单树转换为 a-tree-select 需要的 { value,title,children } 结构
function toTreeOptions(nodes) {
  return (nodes || []).map((item) => ({
    value: item.id,
    title: item.name,
    children: item.children?.length ? toTreeOptions(item.children) : undefined,
  }));
}

// 当前激活的标签页 key：tenant（租户）/package（套餐）/plugin（插件）/integration（集成配置）
const activeKey = ref('tenant');
// 租户与集成列表加载中标志，用于对应表格 loading
const loading = ref(false);
// 启用/禁用状态下拉选项，供租户、套餐、集成配置表单与筛选共用
// 选项由公共字典 enable_status 动态加载，数组内容为接口失败时的兜底选项
const statusOptions = useDictOptions('enable_status', [{ value: 1, label: '启用' }, { value: 0, label: '禁用' }], { valueType: 'number' });
// 集成配置分类选项：对象存储、消息队列、Elasticsearch 日志
// 选项由公共字典 integration_category 动态加载，数组内容为接口失败时的兜底选项
const categoryOptions = useDictOptions('integration_category', [
  { value: 'storage', label: '对象存储' },
  { value: 'mq', label: '消息队列' },
  { value: 'elasticsearch', label: 'Elasticsearch 日志' },
], { valueType: 'string' });
// 将集成分类编码翻译为中文标签，未匹配到时回退显示原值
const categoryLabel = (value) => categoryOptions.find((x) => x.value === value)?.label || value;

// 租户列表数据（一次拉取最多 100 条）
const tenants = ref([]);
// 租户查询条件：keyword 匹配租户名称/编码
const tenantQuery = reactive({ keyword: '' });
// 租户表格列定义：名称、编码、套餐、状态、到期时间、备注、操作
const tenantColumns = [
  { title: '租户名称', dataIndex: 'name', key: 'name' },
  { title: '编码', dataIndex: 'code', key: 'code', width: 130 },
  { title: '套餐', dataIndex: 'packageName', key: 'packageName', width: 130 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '独立数据库', key: 'independentDatabase', width: 180, ellipsis: true },
  { title: '缓存模式', key: 'redisMode', width: 120 },
  { title: '到期时间', dataIndex: 'expireTime', key: 'expireTime', width: 165 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '操作', key: 'actions', width: 250, fixed: 'right' },
];
// 租户套餐列表数据，同时作为租户弹窗中套餐下拉的选项来源
const packages = ref([]);
// 套餐表格列定义：名称、编码、说明、状态、操作
const packageColumns = [
  { title: '套餐名称', dataIndex: 'name', key: 'name' },
  { title: '编码', dataIndex: 'code', key: 'code', width: 130 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '操作', key: 'actions', width: 130 },
];
// 系统插件列表数据，包含插件编码、名称、版本、说明与启用状态
const plugins = ref([]);
// 插件表格列定义：编码、名称、版本、说明、启用开关
const pluginColumns = [
  { title: '插件编码', dataIndex: 'code', key: 'code', width: 160 },
  { title: '名称', dataIndex: 'name', key: 'name', width: 150 },
  { title: '版本', dataIndex: 'version', key: 'version', width: 90 },
  { title: '说明', dataIndex: 'description', key: 'description', ellipsis: true },
  { title: '启用', dataIndex: 'enabled', key: 'enabled', width: 90 },
];
// 集成配置列表数据（对象存储/消息队列/Elasticsearch 等外部系统连接配置）
const integrations = ref([]);
// 集成配置筛选条件：keyword 匹配名称/Provider，category 按分类过滤
const integrationQuery = reactive({ keyword: '', category: undefined });
// 集成配置表格列定义：名称、分类、Provider、状态、备注、操作
const integrationColumns = [
  { title: '配置名称', dataIndex: 'name', key: 'name' },
  { title: '分类', dataIndex: 'category', key: 'category', width: 130 },
  { title: 'Provider', dataIndex: 'provider', key: 'provider', width: 140 },
  { title: '状态', dataIndex: 'status', key: 'status', width: 80 },
  { title: '备注', dataIndex: 'remark', key: 'remark', ellipsis: true },
  { title: '操作', key: 'actions', width: 130 },
];

// 租户弹窗状态：open 显隐、saving 提交 loading、id 为空表示新增、有值表示编辑对应租户
const tenantModal = reactive({ open: false, saving: false, id: null });
// 租户表单数据：name 名称、code 编码、packageId 关联套餐、status 状态、remark 备注
const tenantForm = reactive({ name: '', code: '', packageId: null, status: 1, remark: '' });
// 套餐弹窗状态：open 显隐、saving 提交 loading、id 为空新增、有值编辑
const packageModal = reactive({ open: false, saving: false, id: null });
// 套餐表单数据：name 名称、code 编码、description 说明、menuIds 授权菜单 id 数组、status 状态
const packageForm = reactive({ name: '', code: '', description: '', menuIds: [], status: 1 });
// 套餐授权菜单树选项数据，由后端菜单树递归转换得到
const menuTreeData = ref([]);
// 授权菜单多选树的折叠标签文案：超出 max-tag-count 的已选菜单汇总显示为“+N 项菜单”，避免弹窗被大量标签撑高
function formatMenuTagPlaceholder(omittedValues) {
  return `+${omittedValues.length} 项菜单`;
}
// 加载后端菜单树并转为 TreeSelect 结构；失败时置空避免弹窗报错
async function loadMenuTree() {
  try { menuTreeData.value = toTreeOptions(await getMenuTree()); } catch { menuTreeData.value = []; }
}
// 集成配置弹窗状态：open 显隐、saving 提交 loading、id 为空新增、有值编辑
const integrationModal = reactive({ open: false, saving: false, id: null });
// 返回集成配置表单默认值：分分类预设默认连接参数（本地存储、RabbitMQ 默认 guest、ES 本地地址与默认索引）
const emptyIntegrationForm = () => ({
  name: '', category: 'storage', provider: 'local', status: 1, remark: '',
  endpoint: '', accessKey: '', secretKey: '', bucket: 'lunarxanadu', useSsl: false,
  mqHost: 'localhost', mqPort: 5672, mqUserName: 'guest', mqPassword: 'guest', mqVirtualHost: '/', mqExchange: 'lunarxanadu.events', mqQueue: 'lunarxanadu.events',
  esUrl: 'http://localhost:9200', esIndex: 'lunarxanadu-logs', esUserName: '', esPassword: '', esApiKey: '',
});
// 集成配置表单数据，包含三类配置的全部字段，由 emptyIntegrationForm 初始化
const integrationForm = reactive(emptyIntegrationForm());

// 加载租户列表（单次最多 100 条），按关键字过滤并回填表格
async function loadTenants() {
  loading.value = true;
  try {
    const data = await getTenants({ pageIndex: 1, pageSize: 100, keyword: tenantQuery.keyword || undefined });
    tenants.value = data.items || [];
  } catch {} finally { loading.value = false; }
}
// 加载全部租户套餐，失败时置空列表（同时影响套餐表格与租户弹窗下拉）
async function loadPackages() {
  try { packages.value = (await getTenantPackages()) || []; } catch { packages.value = []; }
}
// 加载系统插件列表（接口返回分页结构时取 items），失败时置空
async function loadPlugins() {
  try { plugins.value = (await getPlugins())?.items || []; } catch { plugins.value = []; }
}
// 加载集成配置列表（单次最多 100 条），按关键字与分类过滤
async function loadIntegrations() {
  loading.value = true;
  try {
    const data = await getIntegrations({ pageIndex: 1, pageSize: 100, keyword: integrationQuery.keyword || undefined, category: integrationQuery.category || undefined });
    integrations.value = data.items || [];
  } catch {} finally { loading.value = false; }
}

// 打开租户弹窗：传入行记录为编辑并回填字段，不传为新增并重置为空表单
function openTenant(record) {
  tenantModal.id = record?.id || null;
  Object.assign(tenantForm, record ? { name: record.name, code: record.code, packageId: record.packageId, status: record.status, remark: record.remark || '' } : { name: '', code: '', packageId: null, status: 1, remark: '' });
  tenantModal.open = true;
}
// 保存租户：校验名称/编码非空，根据是否有 id 判断调用新增或更新接口，成功后关闭弹窗并刷新租户列表
async function saveTenant() {
  if (!tenantForm.name.trim() || !tenantForm.code.trim()) { message.warning('请填写租户名称和编码'); return; }
  tenantModal.saving = true;
  try {
    if (tenantModal.id) await updateTenant(tenantModal.id, tenantForm); else await createTenant(tenantForm);
    message.success('保存成功'); tenantModal.open = false; loadTenants();
  } catch {} finally { tenantModal.saving = false; }
}
// 删除租户：确认后调用删除接口并刷新租户列表
function removeTenant(record) {
  Modal.confirm({ title: `确认删除租户「${record.name}」？`, okType: 'danger', onOk: async () => { await deleteTenant(record.id); message.success('删除成功'); loadTenants(); } });
}
// 数据库类型选项：覆盖常用数据库 SQLite/MySQL/PostgreSQL/SQLServer
const databaseTypeOptions = [
  { value: 'Sqlite', label: 'SQLite（本地文件）' },
  { value: 'MySql', label: 'MySQL' },
  { value: 'PostgreSQL', label: 'PostgreSQL' },
  { value: 'SqlServer', label: 'SQL Server' },
];
// 数据库配置弹窗状态：保存/测试 loading、当前租户、连接测试结果与表单数据（密码不读回）
const dbModal = reactive({
  open: false, saving: false, testing: false, tenant: null, result: '', resultSuccess: false,
  form: { databaseType: 'Sqlite', host: '', port: null, databaseName: '', schema: '', username: '', password: '' },
});
// 按数据库类型展示默认端口提示
const dbDefaultPort = computed(() => {
  if (dbModal.form.databaseType === 'MySql') return 3306;
  if (dbModal.form.databaseType === 'PostgreSQL') return 5432;
  if (dbModal.form.databaseType === 'SqlServer') return 1433;
  return undefined;
});

// 打开数据库配置弹窗：回填数据库类型，其余敏感连接参数需重新输入
function openDatabaseConfig(record) {
  dbModal.tenant = record;
  dbModal.result = '';
  dbModal.resultSuccess = false;
  Object.assign(dbModal.form, {
    databaseType: record.databaseType || 'Sqlite',
    host: '', port: null, databaseName: '', schema: '', username: '', password: '',
  });
  dbModal.open = true;
}

// 校验数据库配置表单：SQLite 无需连接参数，其他数据库校验必填项
function buildDatabasePayload() {
  const f = dbModal.form;
  if (f.databaseType !== 'Sqlite' && (!f.host?.trim() || !f.databaseName?.trim() || !f.username?.trim() || !f.password)) {
    message.warning('请填写主机、数据库名称、用户名和密码');
    return null;
  }
  return {
    databaseType: f.databaseType,
    host: f.host?.trim() || undefined,
    port: f.port || undefined,
    databaseName: f.databaseName?.trim() || undefined,
    schema: f.schema?.trim() || undefined,
    username: f.username?.trim() || undefined,
    password: f.password || undefined,
  };
}

// 测试租户数据库连接：调用后端测试接口并展示成功/失败结果
async function handleTestTenantDatabase() {
  const payload = buildDatabasePayload();
  if (!payload) return;
  dbModal.testing = true;
  dbModal.result = '';
  try {
    const data = await testTenantDatabase(dbModal.tenant.id, payload);
    dbModal.resultSuccess = !!data?.success;
    dbModal.result = data?.message || (data?.success ? '连接成功' : '连接失败');
    message[data?.success ? 'success' : 'error'](dbModal.result);
  } catch {
    // 错误提示由响应拦截器统一处理
  } finally {
    dbModal.testing = false;
  }
}

// 保存配置并一键初始化/同步所有基础表：成功后展示初始管理员账号密码（仅此一次）
async function handleSaveTenantDatabase() {
  const payload = buildDatabasePayload();
  if (!payload) return;
  dbModal.saving = true;
  try {
    const data = await initTenantDatabase(dbModal.tenant.id, payload);
    dbModal.open = false;
    Modal.info({
      title: `${data.databaseType || payload.databaseType} 独立数据库已初始化`,
      content: `数据库：${data.databasePath || data.databaseType || ''}；初始管理员账号：${data.initialAdminAccount || ''}；初始密码：${data.initialAdminPassword || ''}。请妥善保存初始密码。`,
    });
    message.success('基础表初始化完成');
    loadTenants();
  } catch {
    // 错误提示由响应拦截器统一处理
  } finally {
    dbModal.saving = false;
  }
}
// 租户缓存配置弹窗状态：当前租户、缓存模式 shared/dedicated、连接串与测试结果
const redisModal = reactive({
  open: false, saving: false, testing: false, tenant: null, result: '', resultSuccess: false,
  form: { redisMode: 'shared', redisConfiguration: '' },
});

// 打开缓存配置弹窗：回填当前模式，连接串需重新输入（后端不返回明文）
function openRedisConfig(record) {
  redisModal.tenant = record;
  redisModal.result = '';
  redisModal.resultSuccess = false;
  Object.assign(redisModal.form, {
    redisMode: record.dedicatedRedis ? 'dedicated' : 'shared',
    redisConfiguration: '',
  });
  redisModal.open = true;
}

// 校验 Redis 配置并构造请求体
function buildRedisPayload() {
  const mode = redisModal.form.redisMode;
  if (mode === 'dedicated' && !redisModal.form.redisConfiguration.trim()) {
    message.warning('请填写独立 Redis 连接串');
    return null;
  }
  return {
    redisMode: mode,
    redisConfiguration: mode === 'dedicated' ? redisModal.form.redisConfiguration.trim() : undefined,
  };
}

// 测试租户缓存连接并展示结果
async function handleTestTenantRedis() {
  const payload = buildRedisPayload();
  if (!payload) return;
  redisModal.testing = true;
  redisModal.result = '';
  try {
    const data = await testTenantRedis(redisModal.tenant.id, payload);
    redisModal.resultSuccess = !!data?.success;
    redisModal.result = data?.message || (data?.success ? '连接成功' : '连接失败');
    message[data?.success ? 'success' : 'error'](redisModal.result);
  } catch {
    // 错误提示由响应拦截器统一处理
  } finally {
    redisModal.testing = false;
  }
}

// 保存租户缓存配置：成功后关闭弹窗并刷新租户列表；切换后下一次缓存访问立即生效
async function handleSaveTenantRedis() {
  const payload = buildRedisPayload();
  if (!payload) return;
  redisModal.saving = true;
  try {
    await saveTenantRedisConfig(redisModal.tenant.id, payload);
    message.success(payload.redisMode === 'dedicated' ? '独立 Redis 配置已保存' : '已切换为平台共享缓存');
    redisModal.open = false;
    loadTenants();
  } catch {
    // 错误提示由响应拦截器统一处理
  } finally {
    redisModal.saving = false;
  }
}

// 关闭租户独立数据库：二次确认后清空租户数据库路径并回退共享库，磁盘独立库文件保留
function handleDisableTenantDatabase(record) {
  Modal.confirm({
    title: `确认关闭租户「${record.name}」的独立数据库？`,
    content: '关闭后该租户将回退到共享数据库运行，磁盘上的独立数据库文件会保留，可后续重新初始化启用。',
    okText: '关闭',
    okType: 'danger',
    cancelText: '取消',
    async onOk() {
      try {
        await disableTenantDatabase(record.id);
        message.success('已关闭独立数据库');
        loadTenants();
      } catch {
        // 错误提示由响应拦截器统一处理
      }
    },
  });
}
// 打开套餐弹窗：传入记录时回填名称、编码、说明、授权菜单与状态，否则重置为空表单
function openPackage(record) {
  packageModal.id = record?.id || null;
  Object.assign(packageForm, record ? { name: record.name, code: record.code, description: record.description || '', menuIds: record.menuIds || [], status: record.status } : { name: '', code: '', description: '', menuIds: [], status: 1 });
  packageModal.open = true;
}
// 保存套餐：校验名称/编码后按 id 判断新增或更新，成功后刷新套餐列表
async function savePackage() {
  if (!packageForm.name.trim() || !packageForm.code.trim()) { message.warning('请填写套餐名称和编码'); return; }
  packageModal.saving = true;
  try {
    if (packageModal.id) await updateTenantPackage(packageModal.id, packageForm); else await createTenantPackage(packageForm);
    message.success('保存成功'); packageModal.open = false; loadPackages();
  } catch {} finally { packageModal.saving = false; }
}
// 删除套餐：确认后调用删除接口并刷新套餐列表
function removePackage(record) {
  Modal.confirm({ title: `确认删除套餐「${record.name}」？`, okType: 'danger', onOk: async () => { await deleteTenantPackage(record.id); message.success('删除成功'); loadPackages(); } });
}
// 切换插件启用/停用开关：调用后端 togglePlugin，成功后才更新本地行状态，失败时开关保持原值
async function handleTogglePlugin(record, checked) {
  try { await togglePlugin(record.id, checked); record.enabled = checked; message.success('操作成功'); } catch {}
}
// 打开集成配置弹窗：先重置为默认表单；编辑时解析 configJson 并按 category 把对应字段回填到表单
function openIntegration(record) {
  integrationModal.id = record?.id || null;
  Object.assign(integrationForm, emptyIntegrationForm());
  if (record) {
    Object.assign(integrationForm, { name: record.name, category: record.category, provider: record.provider, status: record.status, remark: record.remark || '' });
    try {
      const cfg = JSON.parse(record.configJson || '{}');
      // 对象存储配置：endpoint/accessKey/secretKey/bucket/useSsl
      if (record.category === 'storage') {
        Object.assign(integrationForm, { endpoint: cfg.endpoint || '', accessKey: cfg.accessKey || '', secretKey: cfg.secretKey || '', bucket: cfg.bucket || 'lunarxanadu', useSsl: !!cfg.useSsl });
      } else if (record.category === 'mq') {
        // 消息队列配置：host/port/userName/password/virtualHost/exchange/queue
        Object.assign(integrationForm, { mqHost: cfg.host || 'localhost', mqPort: Number(cfg.port) || 5672, mqUserName: cfg.userName || 'guest', mqPassword: cfg.password || '', mqVirtualHost: cfg.virtualHost || '/', mqExchange: cfg.exchange || 'lunarxanadu.events', mqQueue: cfg.queue || 'lunarxanadu.events' });
      } else {
        // Elasticsearch 配置：url/index/userName/password/apiKey
        Object.assign(integrationForm, { esUrl: cfg.url || 'http://localhost:9200', esIndex: cfg.index || 'lunarxanadu-logs', esUserName: cfg.userName || '', esPassword: cfg.password || '', esApiKey: cfg.apiKey || '' });
      }
    } catch {}
  }
  integrationModal.open = true;
}
// 根据当前分类把表单字段序列化为后端存储的 configJson 字符串（不同分类字段结构不同）
function buildIntegrationConfigJson() {
  if (integrationForm.category === 'storage') {
    return JSON.stringify({
      provider: integrationForm.provider, endpoint: integrationForm.endpoint, accessKey: integrationForm.accessKey,
      secretKey: integrationForm.secretKey, bucket: integrationForm.bucket, useSsl: integrationForm.useSsl,
    });
  }
  if (integrationForm.category === 'mq') {
    return JSON.stringify({
      enabled: integrationForm.status === 1, host: integrationForm.mqHost, port: integrationForm.mqPort,
      userName: integrationForm.mqUserName, password: integrationForm.mqPassword, virtualHost: integrationForm.mqVirtualHost,
      exchange: integrationForm.mqExchange, queue: integrationForm.mqQueue,
    });
  }
  return JSON.stringify({
    enabled: integrationForm.status === 1, url: integrationForm.esUrl, index: integrationForm.esIndex,
    userName: integrationForm.esUserName, password: integrationForm.esPassword, apiKey: integrationForm.esApiKey,
  });
}
// 保存集成配置：校验名称与 Provider 后组装 payload（含序列化后的 configJson），按 id 新增或更新并刷新列表
async function saveIntegration() {
  if (!integrationForm.name.trim() || !integrationForm.provider.trim()) { message.warning('请填写配置名称和 Provider'); return; }
  integrationModal.saving = true;
  const payload = {
    name: integrationForm.name.trim(),
    category: integrationForm.category,
    provider: integrationForm.provider,
    configJson: buildIntegrationConfigJson(),
    status: integrationForm.status,
    remark: integrationForm.remark,
  };
  try {
    if (integrationModal.id) await updateIntegration(integrationModal.id, payload); else await createIntegration(payload);
    message.success('保存成功'); integrationModal.open = false; loadIntegrations();
  } catch {} finally { integrationModal.saving = false; }
}
// 删除集成配置：确认后调用删除接口并刷新集成列表
function removeIntegration(record) {
  Modal.confirm({ title: `确认删除配置「${record.name}」？`, okType: 'danger', onOk: async () => { await deleteIntegration(record.id); message.success('删除成功'); loadIntegrations(); } });
}

// 页面挂载时并行加载四个标签页的数据与套餐授权菜单树
onMounted(async () => {
  await Promise.all([loadTenants(), loadPackages(), loadPlugins(), loadIntegrations(), loadMenuTree()]);
});
</script>

<style scoped>
.tip {
  color: var(--lx-text-secondary);
  font-size: 12px;
}
</style>
