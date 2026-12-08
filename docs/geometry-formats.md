# Formatos geograficos: suporte atual e avaliacao

## Escopo

O GISORA e uma aplicacao Blazor WebAssembly, local-first, sem backend de dados. Toda leitura e escrita de arquivo acontece no navegador. Este documento registra o que esta implementado e a avaliacao dos formatos KML, GeoPackage e Shapefile, sem prometer suporte que nao existe.

## Implementado: GeoJSON

- Importacao de arquivos `GeoJSON` (`FeatureCollection`, `Feature` ou geometria isolada) para atualizar a geometria de imoveis existentes na tela Dados.
- Importacao de `GeoJSON` como camada de referencia na tela Importar dados.
- Exportacao de um imovel, de uma camada do mapa ou de um conjunto filtrado de imoveis.
- CRS de origem e de saida explicitamente selecionados: `EPSG:4326` e `EPSG:31978` a `EPSG:31985` (SIRGAS 2000 / UTM zonas 18S a 25S).
- Transformacao de coordenadas via `ICoordinateTransformer` (Proj4js), executada apenas quando o CRS de origem difere do destino.
- Metadados de origem, CRS de origem, CRS de destino, data de exportacao e quantidade de feicoes gravados no membro `gisora` do `FeatureCollection`.
- Cada feicao carrega `id`, `properties` (tipo, inscricao e areas quando disponiveis) e `geometry`.
- Limites: 10 MB e 5000 feicoes por arquivo. Arquivo acima do limite, JSON invalido, tipo nao suportado ou CRS desconhecido falham com mensagem explicita.

Contrato de importacao:

- A feicao e associada ao imovel pelo `id` (GUID do imovel) ou, na falta dele, pela propriedade `inscricao`.
- Feicoes sem imovel correspondente sao informadas e descartadas; nenhum imovel novo e criado e nenhum dado e inventado.
- Geometrias `Polygon` e `MultiPolygon` sao persistidas no cadastro do imovel. `MultiPolygon` representa partes separadas do mesmo imovel (por exemplo, edificacao principal e anexo). `Point` e `LineString` continuam disponiveis para desenho e visualizacao, mas nao substituem a geometria cadastral do lote.
- A geometria importada passa pela mesma validacao do desenho assistido: anel fechado, minimo de vertices, auto-intersecao e sobreposicao com outros imoveis.
- Cada importacao bem-sucedida grava um registro com origem, CRS de origem, CRS de destino, data e quantidade de feicoes.

Formato de exportacao:

```json
{
  "type": "FeatureCollection",
  "features": [
    {
      "type": "Feature",
      "id": "018f4a4e-....",
      "properties": { "tipo": "imovel", "inscricao": "001.002.003", "areaLoteM2": "500", "crs": "EPSG:4326" },
      "geometry": { "type": "Polygon", "coordinates": [[[...]]] }
    }
  ],
  "gisora": {
    "origin": "imovel",
    "sourceCrs": "EPSG:4326",
    "targetCrs": "EPSG:4326",
    "exportedAt": "2026-11-14T12:00:00.0000000+00:00",
    "featureCount": "1"
  }
}
```

O arquivo gerado e reimportavel pela propria tela de dados. `gisora.sourceCrs` e lido como sugestao quando o usuario escolhe deteccao automatica; o CRS selecionado na tela sempre prevalece.

## Implementado: camadas de referencia (KML, KMZ, DXF, CSV)

A tela **Importar dados** cria camadas de referencia para consulta no mapa. A importacao nao cria nem altera imoveis, quadras ou outros cadastros; o dado importado pode ser ocultado, removido e exportado como qualquer camada do mapa.

- **KML/KMZ**: leitura de `Placemark` com `Point`, `LineString`, `Polygon` e `gx:Track` (rota de voo). KMZ e descompactado no navegador para localizar o documento KML. KML usa sempre WGS 84 (`EPSG:4326`).
- **DXF**: leitura de `LWPOLYLINE`, `POLYLINE`/`VERTEX`, `LINE`, `POINT` e `CIRCLE` (aproximado por poligono de 32 lados). A camada e o nome da entidade viram atributos.
- **CSV**: leitura de pontos com cabecalho. As colunas sao detectadas por nome (`lat`/`latitude`/`y`/`northing` e `lon`/`lng`/`longitude`/`x`/`easting`), com separador virgula, ponto e virgula ou tabulacao.
- **GeoJSON**: aceita `FeatureCollection`, `Feature` ou geometria isolada e le `gisora.sourceCrs` ou o `crs` legado quando o CRS esta em deteccao automatica. Identificadores URN/OGC, como `urn:ogc:def:crs:EPSG::31984`, sao normalizados.
- **GeoJSON Lines**: aceita `.geojsonl`, `.ndgeojson` e `.jsonl` com um `Feature` ou geometria por linha. Linhas invalidas sao informadas e ignoradas.
- **CRS de origem**: KML/KMZ sao fixos em WGS 84. Para DXF, CSV e GeoJSON o usuario escolhe o CRS de origem; a transformacao para WGS 84 usa `ICoordinateTransformer` (Proj4js).
- **Limites**: 10 MB e 5000 feicoes por arquivo. Estilos, GroundOverlay, `NetworkLink`, blocos e textos de CAD ficam fora do escopo e sao informados como aviso quando aplicavel.
- **Unidades de CAD**: o DXF nao traz CRS confiavel; as coordenadas sao interpretadas no CRS escolhido e devem estar em metros. Desenhos em unidades diferentes precisam ser convertidos antes da importacao.
- **Persistencia**: as camadas ficam no `localStorage` deste navegador, no namespace `reference-layers`, junto do nome, formato, CRS de origem, cor, visibilidade, data e GeoJSON.

## Avaliacao: GeoPackage

- **Natureza**: contêiner SQLite da OGC com tabelas, `gpkg_spatial_ref_sys`, geometrias WKB e indices espaciais opcionais.
- **Leitura no navegador**: tecnicamente viavel com SQLite compilado para WebAssembly (`sql.js`, `wa-sqlite` ou `@sqlite.org/sqlite-wasm`), carregando o arquivo em um sistema de arquivos virtual.
- **Escrita no navegador**: possivel, mas exige criar esquema OGC, inserir WKB e manter metadados de CRS; o custo e alto para o ganho na POC.
- **Limites**: dependencia binaria grande (da ordem de megabytes), inicializacao assincrona, copia do arquivo para memoria, ausencia de suporte direto a R*Tree sem extensao, dificuldade de depuracao no navegador e variacao entre navegadores.
- **Risco**: o esforco de implementacao e manutencao supera o de GeoJSON e KML somados.
- **Decisao**: nao implementado. Reavaliar apenas se houver requisito de intercambio com bases oficiais em GeoPackage.

## Avaliacao: Shapefile

- **Natureza**: conjunto de arquivos binarios (`.shp`, `.shx`, `.dbf`, `.prj`, opcional `.cpg`). Nao e um arquivo unico.
- **Leitura no navegador**: viavel com `shpjs`/`shapefile-js` (MIT) e `proj4` para o `.prj`. Aceita geometrias e atributos do DBF.
- **Escrita no navegador**: exige gerar `.shp`, `.shx`, `.dbf`, `.prj` e empacotar em ZIP; nao ha caminho simples e o resultado precisa ser validado em ferramenta externa.
- **Limites**: codificacao do DBF (`.cpg`) e causa comum de acentos corrompidos; nomes de campo limitados a 10 caracteres; um unico tipo de geometria por arquivo; ordem de aneis e multipartes exigem cuidado; sem metadados ricos de CRS alem do `.prj`.
- **Risco**: alto para escrita, medio para leitura, com armadilhas de codificacao e de geometria que nao aparecem nos testes automatizados.
- **Decisao**: nao implementado. Se necessario, limitar a importacao de leitura e deixar a exportacao para uma ferramenta desktop.

## Comparativo

| Formato | Leitura no navegador | Escrita no navegador | CRS | Risco | Situacao |
| --- | --- | --- | --- | --- | --- |
| GeoJSON | Sim, nativa com `System.Text.Json` | Sim | Explicito no arquivo e nos metadados | Baixo | Implementado |
| KML/KMZ | Sim (`XDocument` + `ZipArchive`) | Nao | Fixo em WGS 84 | Baixo | Implementado como camada de referencia |
| DXF | Sim (parser de entidades 2D) | Nao | Escolhido na importacao | Medio | Implementado como camada de referencia |
| CSV (pontos) | Sim (parser proprio) | Nao | Escolhido na importacao | Baixo | Implementado como camada de referencia |
| GeoJSON Lines | Sim (uma feicao por linha) | Nao | Escolhido na importacao | Baixo | Implementado como camada de referencia |
| GeoPackage | Sim com SQLite WASM | Sim, com custo alto | Tabela `gpkg_spatial_ref_sys` | Alto | Avaliado |
| Shapefile | Sim (`shpjs` + `proj4`) | Complexo (multiarquivo + ZIP) | `.prj` + `proj4` | Medio a alto | Avaliado |

## Regras de seguranca e qualidade

- Nenhum arquivo e enviado a servidor; leitura e escrita ocorrem no navegador.
- Limite de 10 MB e 5000 feicoes por importacao, verificado antes do parse.
- Formatos que exigem GDAL ou biblioteca nativa, como ESRI File Geodatabase (`.gdb`), DWG, GeoTIFF e LAS/LAZ, nao sao suportados no navegador. Converta para KML, DXF, CSV, GeoJSON, GeoPackage ou Shapefile antes de importar.
- Arquivo invalido nao altera dados existentes: a importacao e aplicada feicao a feicao e cada uma passa por validacao.
- Dado importado preserva a origem, o CRS de origem, o CRS de destino e a data no registro de importacao.
- Nenhuma transformacao silenciosa: o CRS de origem e o de destino aparecem na tela e no arquivo exportado.
