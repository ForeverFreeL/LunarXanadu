<template>
  <a-config-provider :locale="localeStore.antdLocale" :theme="themeStore.antdTheme">
    <router-view />
  </a-config-provider>
</template>

<script setup>
import { useLocaleStore } from './stores/locale';
import { useThemeStore } from './stores/theme';

const localeStore = useLocaleStore();
const themeStore = useThemeStore();

themeStore.apply();
localeStore.apply();
</script>
