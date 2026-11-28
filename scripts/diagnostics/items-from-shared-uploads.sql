-- SOMENTE LEITURA. Lista itens de inventário que apontam para um asset de outra pessoa sem nada que explique como chegaram.
--
-- Antes da correção de 28/11/2026, enviar (ou descompactar) um arquivo com os mesmos bytes de um arquivo já enviado por outra conta criava um item do asset dela,
-- com todos os direitos. Todo caminho legítimo entre pessoas deixa rastro: pedido no mercado, histórico de donos ou "copiado de". O que não tem nenhum aparece aqui,
-- junto com as cópias feitas desses itens.
--
-- Não alcança: itens vendidos como conteúdo de um objeto a partir de um item destes, nem objetos já colocados nas ilhas. Confira cada linha antes de mexer em dados.
--
-- Uso:  psql "<conexão>" -f scripts/diagnostics/items-from-shared-uploads.sql
BEGIN TRANSACTION READ ONLY;

WITH RECURSIVE first_record AS (
    -- the first thing the history says about an item ('legacy' only says it already existed when the history began)
    SELECT DISTINCT ON (item_id) item_id, reason, from_user_id
    FROM inventory.item_owners
    WHERE reason <> 'legacy'
    ORDER BY item_id, at, id
),
suspect (id, why) AS (
    SELECT i.id,
           CASE WHEN f.item_id IS NULL THEN 'sem registro de como chegou' ELSE 'passou adiante por quem não tinha registro de como o obteve' END
    FROM inventory.items i
    JOIN inventory.assets a ON a.id = i.asset_id
    LEFT JOIN first_record f ON f.item_id = i.id
    WHERE i.copied_from_item_id IS NULL
      AND NOT EXISTS (SELECT 1 FROM marketplace.orders o WHERE o.inventory_item_id = i.id)
      AND ((f.item_id IS NULL AND i.owner_user_id <> a.owner_user_id)
        OR (f.reason IN ('transfer', 'gift', 'resale') AND f.from_user_id <> a.owner_user_id))
    UNION
    SELECT c.id, 'cópia de um item desta lista'
    FROM inventory.items c
    JOIN suspect s ON c.copied_from_item_id = s.id
)
SELECT i.id AS item, holder.username AS quem_tem, a.id AS asset, a.name AS nome_do_asset, maker.username AS dono_do_asset, a.category AS categoria,
       i.created_at AS criado_em, coalesce(i.origin, '') AS origem, i.status, i.deleted_at IS NOT NULL AS na_lixeira, s.why AS motivo
FROM suspect s
JOIN inventory.items i ON i.id = s.id
JOIN inventory.assets a ON a.id = i.asset_id
LEFT JOIN identity.users holder ON holder.id = i.owner_user_id
LEFT JOIN identity.users maker ON maker.id = a.owner_user_id
ORDER BY maker.username, holder.username, i.created_at;

ROLLBACK;
