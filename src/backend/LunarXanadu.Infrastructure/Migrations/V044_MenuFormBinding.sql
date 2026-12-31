-- V044 系统菜单与按钮关联在线表单
-- 说明：页面菜单和按钮权限节点均可关联在线表单；页面菜单关联后作为在线表单运行时页面打开，按钮关联后点击以弹窗打开对应在线表单。
ALTER TABLE sys_menu ADD COLUMN form_def_id INTEGER NULL;
