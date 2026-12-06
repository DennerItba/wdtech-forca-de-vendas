# Evidências estáticas do Balcão original

Fonte: classes.dex de balcao1111(1).apk. Extração de strings, não descompilação de fluxo.

- ESTACAO, ID_PDV, ID_PDV_ORIGEM, ID_PDV_SELECIONADO, ID_PDV_PGTO, ID_PDV_DIU, ID_PDV_FILTRA.
- buscaEstacao, fillMapsEstacao, spnEstacao, geraXML, enviarPedidoPendente, ProcPedido, CallMethodOnServerJSON.
- Critério literal: `{"ClassName":"TCriteria","SearchName":"C_MB_TB_PDV","CritList":[],"OrdList":[]}`.
- C_MB_FN_PGTO possui parâmetro ID_PDV com DataType 24.
- INSERT local TB_PDV contém ID_PDV,NRO,TIPO,ID_EMP.
- INSERT local tb_configuracoes contém ESTACAO, ID_PDV, VENDA_NEG, ID_TIPO_ESTOQUE, ID_EMP, ID_VEND, VR_DESCONTO_MAX, ASS_VEND_PEDIDO.

## Implementação a validar localmente
Consultar PDVs via DataSnap em leitura, filtrar empresa no backend, validar seleção administrativa e formas de pagamento por PDV. Preservar estação e PDV no contexto offline. Rastrear geraXML/enviarPedidoPendente até ProcPedido com descompilador e confirmar assinatura, envelope e campos antes de alterar payload. A presença de strings não prova que ID_PDV_ORIGEM ou ID_PDV_SELECIONADO integrem o payload. Não ativar escrita sem homologação e autorização. Não publicar APK, credenciais ou dados de clientes.
