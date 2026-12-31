<!--
  在线表单运行时页面（views/system/form/runtime/index.vue）
  业务定位：供菜单管理中“关联在线表单”的页面菜单直接打开，按路由 meta.formDefId 加载在线表单并渲染填写界面。
  核心逻辑：页面菜单动态路由在 menu.formDefId 存在时统一映射到本组件，路由切换不同关联表单菜单时自动重新加载。
-->
<template>
  <div class="online-form-runtime-page" data-testid="online-form-runtime-page">
    <a-card class="page-card" :bordered="false">
      <online-form-widget v-if="formId" :form-id="formId" :show-title="true" />
      <a-result v-else status="warning" title="当前菜单未关联在线表单" sub-title="请在菜单管理中为该页面选择关联的在线表单" />
    </a-card>
  </div>
</template>

<script setup>
import { computed } from 'vue';
import { useRoute } from 'vue-router';
import OnlineFormWidget from '../../../../components/OnlineFormWidget.vue';

const route = useRoute();
// 从动态路由 meta 读取当前菜单关联的在线表单主键
const formId = computed(() => Number(route.meta?.formDefId) || null);
</script>
