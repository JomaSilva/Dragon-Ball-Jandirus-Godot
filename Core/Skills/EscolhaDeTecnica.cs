namespace Jandirus.Core.Skills;

/// <summary>(2026-12-07, o pedido 312) O que uma opcao da janela de escolha pede antes de mandar: nada, um texto ou um numero.</summary>
public enum ValorDaOpcao : byte { Nenhum, Texto, Numero }

/// <summary>
/// (2026-12-07, o pedido 312) UMA OPCAO DA JANELA DE ESCOLHA DE UMA SKILL. <see cref="Pedido"/> e o que o clique manda pelo
/// `C2S.Habilidade` (`Telepathy:#7:`, `Expand_Body:2`); com <see cref="ValorDaOpcao.Texto"/> ou <see cref="ValorDaOpcao.Numero"/> o
/// cliente pergunta (<see cref="Pergunta"/>) e manda o pedido com a resposta colada no fim. <see cref="RotuloCru"/> e
/// <see cref="DetalheCru"/>: nome de gente e frase de jogador, que nao passam pelo tradutor.
/// </summary>
public readonly record struct OpcaoDeTecnica(string Rotulo, string Detalhe, string Pedido, bool RotuloCru, bool DetalheCru,
											 ValorDaOpcao Valor, string Pergunta, string Inicial, int Min, int Max)
{
	public static OpcaoDeTecnica Simples(string rotulo, string detalhe, string pedido, bool rotuloCru = false, bool detalheCru = false) =>
		new(rotulo, detalhe, pedido, rotuloCru, detalheCru, ValorDaOpcao.Nenhum, "", "", 0, 0);

	public static OpcaoDeTecnica ComTexto(string rotulo, string detalhe, string pedido, string pergunta, string inicial,
										  bool rotuloCru = false, bool detalheCru = false) =>
		new(rotulo, detalhe, pedido, rotuloCru, detalheCru, ValorDaOpcao.Texto, pergunta, inicial, 0, 0);

	public static OpcaoDeTecnica ComNumero(string rotulo, string pedido, string pergunta, int min, int max) =>
		new(rotulo, "", pedido, false, false, ValorDaOpcao.Numero, pergunta, "", min, max);
}

/// <summary>
/// (2026-12-07, o pedido 312) A JANELA DE ESCOLHA DE UMA SKILL: o que o aperto nu mandava DIGITAR no chat (o dono: "Telepathy e
/// outras skills como na imagem n estao funcionando como deveriam") vira uma lista de botoes. <see cref="Direta"/> com UMA opcao de
/// texto ou numero: o cliente abre a caixa direto, sem a lista. Montada pelo servidor; viaja pelo `Net/FioDaEscolha.cs`.
/// </summary>
public sealed record EscolhaDeTecnica(string Verbo, string Titulo, string Subtitulo, bool Direta, List<OpcaoDeTecnica> Opcoes);
