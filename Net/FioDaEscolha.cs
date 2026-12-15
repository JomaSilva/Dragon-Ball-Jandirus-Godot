using Jandirus.Core.Skills;
using LiteNetLib.Utils;

namespace Jandirus.Net;

/// <summary>
/// (2026-12-07, o pedido 312) A JANELA DE ESCOLHA DE UMA SKILL NO FIO -- o corpo do <see cref="Protocol.S2C.EscolhaDaTecnica"/>, escrito
/// pelo servidor (`GameServer.MandarEscolhaDeTecnica`) e lido pelo cliente (`TelaDeEscolha`) por aqui. O dono: "Telepathy e outras skills
/// como na imagem n estao funcionando como deveriam" -- o aperto nu mandava DIGITAR `Skill:argumento`, e o chat do port nao digita verbo.
///
/// Layout, depois do opcode: `string verbo` (32) + `string titulo` (64) + `string subtitulo` (256) + `bool direta` + `ushort n` + n x
/// (`string rotulo` + `string detalhe` + `string pedido`, 256 cada, + `byte bits`; com o bit 4, `string pergunta` + `string inicial`;
/// com o bit 8, `string pergunta` + `int min` + `int max`). Bits: 1 rotulo cru, 2 detalhe cru (nome de gente e frase de jogador nao
/// passam pelo tradutor), 4 pede texto, 8 pede numero. O `GetString(max)` devolve vazio acima do teto, entao quem escreve corta.
/// O `n` e `ushort`, como o do Kai Kai: a Telepathy lista toda mente achavel do mundo, e um teto baixo esconderia gente da janela.
/// </summary>
public static class FioDaEscolha
{
	public const int MaxVerbo = 32;
	public const int MaxTitulo = 64;
	public const int MaxTexto = FioDaHabilidade.MaxId;

	private const byte BitRotuloCru = 1, BitDetalheCru = 2, BitTexto = 4, BitNumero = 8;

	public static void Escrever(NetDataWriter w, EscolhaDeTecnica e)
	{
		w.Put(FioDoKaiKai.Cortar(e.Verbo, MaxVerbo));
		w.Put(FioDoKaiKai.Cortar(e.Titulo, MaxTitulo));
		w.Put(FioDoKaiKai.Cortar(e.Subtitulo, MaxTexto));
		w.Put(e.Direta);
		int n = Math.Min(e.Opcoes.Count, ushort.MaxValue);
		w.Put((ushort)n);
		for (int i = 0; i < n; i++)
		{
			OpcaoDeTecnica o = e.Opcoes[i];
			w.Put(FioDoKaiKai.Cortar(o.Rotulo, MaxTexto));
			w.Put(FioDoKaiKai.Cortar(o.Detalhe, MaxTexto));
			w.Put(FioDoKaiKai.Cortar(o.Pedido, MaxTexto));
			byte valor = o.Valor switch { ValorDaOpcao.Texto => BitTexto, ValorDaOpcao.Numero => BitNumero, _ => 0 };
			w.Put((byte)((o.RotuloCru ? BitRotuloCru : 0) | (o.DetalheCru ? BitDetalheCru : 0) | valor));
			if (o.Valor == ValorDaOpcao.Texto)
			{
				w.Put(FioDoKaiKai.Cortar(o.Pergunta, MaxTexto));
				w.Put(FioDoKaiKai.Cortar(o.Inicial, MaxTexto));
			}
			else if (o.Valor == ValorDaOpcao.Numero)
			{
				w.Put(FioDoKaiKai.Cortar(o.Pergunta, MaxTexto));
				w.Put(o.Min);
				w.Put(o.Max);
			}
		}
	}

	public static EscolhaDeTecnica Ler(NetDataReader r)
	{
		string verbo = r.GetString(MaxVerbo);
		string titulo = r.GetString(MaxTitulo);
		string subtitulo = r.GetString(MaxTexto);
		bool direta = r.GetBool();
		int n = r.GetUShort();
		var opcoes = new List<OpcaoDeTecnica>(n);
		for (int i = 0; i < n; i++)
		{
			string rotulo = r.GetString(MaxTexto);
			string detalhe = r.GetString(MaxTexto);
			string pedido = r.GetString(MaxTexto);
			byte bits = r.GetByte();
			bool rotuloCru = (bits & BitRotuloCru) != 0, detalheCru = (bits & BitDetalheCru) != 0;
			if ((bits & BitTexto) != 0)
			{
				string pergunta = r.GetString(MaxTexto);
				string inicial = r.GetString(MaxTexto);
				opcoes.Add(OpcaoDeTecnica.ComTexto(rotulo, detalhe, pedido, pergunta, inicial, rotuloCru, detalheCru));
			}
			else if ((bits & BitNumero) != 0)
			{
				string pergunta = r.GetString(MaxTexto);
				int min = r.GetInt();
				int max = r.GetInt();
				opcoes.Add(new OpcaoDeTecnica(rotulo, detalhe, pedido, rotuloCru, detalheCru, ValorDaOpcao.Numero, pergunta, "", min, max));
			}
			else
				opcoes.Add(OpcaoDeTecnica.Simples(rotulo, detalhe, pedido, rotuloCru, detalheCru));
		}
		return new EscolhaDeTecnica(verbo, titulo, subtitulo, direta, opcoes);
	}
}
