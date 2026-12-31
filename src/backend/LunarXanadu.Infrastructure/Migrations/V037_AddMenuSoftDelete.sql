-- V037 菜单页面选项增加是否软删除
-- 说明：为 sys_menu 增加 soft_delete 字段，记录页面选项“是否软删除”，供业务页面判断删除数据时是否采用标记删除；
--       历史菜单统一默认 0（不启用软删除），不影响既有权重与路由逻辑。

ALTER TABLE sys_menu ADD COLUMN soft_delete INTEGER NOT NULL DEFAULT 0;
