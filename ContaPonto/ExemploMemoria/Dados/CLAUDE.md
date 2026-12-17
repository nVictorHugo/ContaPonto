# Dados – SQLite

- SQL escrito à mão com parâmetros (`@nome`); sem ORM. Manter assim.
- Cada método abre e fecha a própria conexão.
- Importar PDF **nunca** sobrescreve dias existentes (INSERT OR IGNORE pela data).
  Qualquer mudança nessa regra precisa preservar os ajustes manuais.
- Não há migrações: o schema é criado com `CREATE TABLE IF NOT EXISTS`. Adicionar
  coluna exige tratar bancos antigos já existentes na máquina do usuário.

Schema e formatos das colunas: `../docs/banco-dados.md`.
