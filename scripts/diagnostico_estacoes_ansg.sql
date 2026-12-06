-- Executar conectado ao ANSG. Não altera dados nem estrutura.
BEGIN TRANSACTION READ ONLY;
SET LOCAL statement_timeout = '15s';
SELECT current_database() AS banco;
-- Candidatos a cadastro e campos de estação, terminal ou equipamento.
SELECT table_schema, table_name, column_name, data_type
FROM information_schema.columns
WHERE table_schema NOT IN ('pg_catalog','information_schema')
AND (table_name ~* '(estac|esta[cç][aã]o|terminal|workstation)' OR column_name ~* '(estac|esta[cç][aã]o|terminal|workstation|id_est($|_)|id_maq|id_pdv)')
ORDER BY table_schema, table_name, ordinal_position;
-- Estrutura completa das tabelas de pedidos e parâmetros conhecidos.
SELECT table_name,column_name,data_type,is_nullable,column_default
FROM information_schema.columns
WHERE table_schema='public' AND table_name IN ('vnd_pedido','vnd_pedido_prod','vnd_pedido_pgto','cg_emp_par')
ORDER BY table_name,ordinal_position;
-- Restrições e relacionamentos envolvendo pedidos ou candidatos a estações.
SELECT conrelid::regclass AS origem, conname, pg_get_constraintdef(oid) AS definicao
FROM pg_constraint
WHERE contype IN ('f','p','u') AND (conrelid::regclass::text ~* '(vnd_pedido|estac|terminal)' OR (contype='f' AND confrelid::regclass::text ~* '(estac|terminal)'))
ORDER BY 1,2;
ROLLBACK;
