<!--
  页面/组件说明：src/LunarXanadu.Frontend/src/views/system/robot/index.vue
  功能概述：Vue 3 管理端页面、组件与接口封装（负责模板展示、脚本状态管理、接口调用与用户交互处理）。
-->
<template>
  <div>
    <a-card class="page-card" :bordered="false" title="机器人通知">
      <a-alert
        show-icon
        style="margin-bottom: 16px"
        :type="config.mode === 'Http' ? 'info' : 'warning'"
        :message="`当前模式：${config.mode === 'Http' ? '真实 Webhook 调用' : 'Log 模拟发送'}`"
        :description="`钉钉：${config.dingTalkConfigured ? '已配置 Webhook' : '未配置'}；企业微信：${config.weComConfigured ? '已配置 Webhook' : '未配置'}`"
      />
      <a-form layout="vertical">
        <a-form-item label="通知渠道">
          <a-radio-group v-model:value="form.channel">
            <a-radio-button value="dingtalk">钉钉机器人</a-radio-button>
            <a-radio-button value="wecom">企业微信机器人</a-radio-button>
          </a-radio-group>
        </a-form-item>
        <a-form-item label="消息内容">
          <a-textarea v-model:value="form.content" :rows="4" :maxlength="2000" placeholder="请输入要发送的测试消息" data-testid="robot-content" />
        </a-form-item>
        <a-button type="primary" :loading="sending" data-testid="robot-send" @click="handleSend">发送测试</a-button>
      </a-form>
      <a-alert v-if="resultMessage" style="margin-top: 16px" type="success" show-icon :message="resultMessage" data-testid="robot-result" />
    </a-card>
  </div>
</template>

<script setup>
// ===== 脚本逻辑区：响应式状态、计算属性、接口调用与页面事件方法 =====
import { onMounted, reactive, ref } from 'vue';
import { message } from 'ant-design-vue';
import { getRobotConfig, testRobotNotify } from '../../../api/operations';

// 响应式状态/监听：config（配置）
const config = reactive({ mode: 'Log', dingTalkConfigured: false, weComConfigured: false });
// 响应式状态/监听：form（表单数据）
const form = reactive({ channel: 'dingtalk', content: 'LunarXanadu 测试消息' });
// 响应式状态/监听：sending
const sending = ref(false);
// 响应式状态/监听：resultMessage（结果消息）
const resultMessage = ref('');

// 方法说明：loadConfig —— 加载配置
async function loadConfig() {
  try { Object.assign(config, (await getRobotConfig()) || {}); } catch {}
}
// 方法说明：handleSend —— 处理发送
async function handleSend() {
  if (!form.content.trim()) { message.warning('请输入消息内容'); return; }
  sending.value = true;
  resultMessage.value = '';
  try {
    const data = await testRobotNotify({ channel: form.channel, content: form.content.trim() });
    message.success('发送成功');
    resultMessage.value = `${data.channel}（${data.mode}）：${data.message}`;
  } catch {} finally { sending.value = false; }
}
onMounted(loadConfig);
</script>
