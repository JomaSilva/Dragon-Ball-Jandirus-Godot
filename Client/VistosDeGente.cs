using System.Collections.Generic;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Client;

/// <summary>
/// ============================ A ULTIMA APARENCIA DE CADA PESSOA QUE EU VI ============================
/// O dono (2026-09-04): *"na aba de People poderia aparecer uma 'foto' da aparencia dessa pessoa na
/// ultima vez que voce a viu, pra voce nao ter que lembrar so pelo nome"*.
///
/// A foto e a APARENCIA (`Appearance`: corpo, cabelo, roupa, cores), e nao um pixel: o `PeerLook` que
/// veste cada corpo que entra no meu campo de visao ja traz tudo o que a tela precisa pra desenhar a
/// pessoa de novo -- e e disso que o cartao da aba People se veste (`MenuJogo.Gente`), com o MESMO
/// `CharacterVisual` que desenha o jogador no mundo e o retrato na selecao de personagem.
///
/// E "DA ULTIMA VEZ QUE VOCE A VIU", literalmente: quem guarda e o CLIENTE, no `user://`, porque e a
/// memoria DESTE jogador -- o servidor nao sabe (nem deve saber) o que cada um lembra de quem. Roupa
/// trocada, cabelo novo, forma: o cartao mostra o que os meus olhos viram por ultimo, e nao a ficha
/// atual do outro. Por NOME, que e a chave que a aba People tem (`ConhecidoInfo.Nome`).
///
/// NO DISCO PELO MESMO FORMATO DO FIO (`PutAppearance`/`GetAppearance`): um segundo serializador da
/// aparencia divergiria do primeiro na primeira camada nova -- e ja aconteceu com o `Rgb` e o STJ.
/// ================================================================================================
/// </summary>
public static class VistosDeGente
{
	public readonly record struct Visto(string Raca, string Genero, Appearance Aparencia);

	private const string Arquivo = "user://vistos.dat";
	private const int Versao = 4;

	private static readonly Dictionary<string, Visto> _vistos = [];
	private static bool _carregado;

	private static VisualCatalog? _catalogo;
	private static bool _catalogoLido;

	/// <summary>
	/// O CATALOGO VISUAL que veste um retrato -- o mesmo `visual.json` da selecao de personagem
	/// (`CharacterSelect`) e do mundo (`World`), lido uma vez. Nulo quando o arquivo nao existe (o
	/// AssetPipeline nao rodou): ai a aba mostra o cartao sem foto, e nao um retangulo cinza.
	/// </summary>
	public static VisualCatalog? Catalogo
	{
		get
		{
			if (_catalogoLido) return _catalogo;
			_catalogoLido = true;
			const string dados = "res://Assets/Data/visual.json";
			if (Godot.FileAccess.FileExists(dados))
				_catalogo = VisualCatalog.Parse(Godot.FileAccess.GetFileAsString(dados));
			return _catalogo;
		}
	}

	/// <summary>A aparencia de `nome` como eu a vi por ultimo, ou nulo se nunca a vi com estes olhos.</summary>
	public static Visto? De(string nome)
	{
		Carregar();
		return _vistos.TryGetValue(nome, out Visto v) ? v : null;
	}

	/// <summary>Quantas pessoas eu ja vi -- so pra bancada e log.</summary>
	public static int Quantos { get { Carregar(); return _vistos.Count; } }

	/// <summary>
	/// ANOTA o que o `PeerLook` acabou de vestir. Vai pro disco NO MESMO QUADRO -- e uma memoria que nao pode depender de o jogo
	/// fechar bem --, mas numa gravacao so: ver <see cref="PedirAGravacao"/>.
	/// </summary>
	public static void Anotar(string nome, string raca, string genero, Appearance ap)
	{
		if (nome.Length == 0 || ap == null) return;
		Carregar();
		_vistos[nome] = new Visto(raca, genero, ap);
		AnotacoesDeTeste++;
		PedirAGravacao();
	}

	/// <summary>
	/// (2026-11-21, o pedido 240) UMA GRAVACAO POR QUADRO, E NAO UMA POR PESSOA. O `Anotar` regravava o arquivo INTEIRO na hora, por ser
	/// "um evento raro (uma vez por pessoa que entra na tela)" -- mas todo corpo que entra na tela e uma pessoa (o NPC e o bicho
	/// inclusive), e eles chegam em grupo. Medido na `--diagestouro --avulsos` em 2026-11-21: 0,4 ms de thread principal por gravacao, com
	/// o arquivo em 10 KB -- e o quadro em que chegam as aparencias de um grupo gastava 5,7 a 6,0 ms de script com doze delas, 7,6 a 7,7
	/// com dezesseis e 14 a 16 com trinta e duas a trinta e seis. Com uma gravacao so: 0,9 a 4,3 ms, quase sempre 1,0. A primeira anotacao
	/// do quadro pede a gravacao numa chamada ADIADA, que o motor roda depois do ultimo `_Process` deste mesmo quadro; as seguintes so
	/// anotam.
	/// </summary>
	private static void PedirAGravacao()
	{
		if (_gravacaoPedida) return;
		_gravacaoPedida = true;
		Callable.From(GravarOQueFoiAnotado).CallDeferred();
	}

	private static bool _gravacaoPedida;

	private static void GravarOQueFoiAnotado()
	{
		_gravacaoPedida = false;
		Gravar();
	}

	/// <summary>Quantas vezes o `Anotar` anotou, e quantas vezes o arquivo foi gravado, desde que o processo subiu. Pra bancada (`--diagestouro --avulsos`).</summary>
	public static int AnotacoesDeTeste { get; private set; }

	/// <inheritdoc cref="AnotacoesDeTeste"/>
	public static int GravacoesDeTeste { get; private set; }

	/// <summary>
	/// A raca que o ARQUIVO guarda pra `nome`, lida do disco agora -- nulo sem arquivo, sem a pessoa nele, ou com um arquivo que nao se le.
	/// Pra bancada: e por aqui que ela ve se a gravacao adiada chegou ao disco.
	/// </summary>
	public static string? RacaNoDiscoDeTeste(string nome)
	{
		if (!Godot.FileAccess.FileExists(Arquivo)) return null;
		try
		{
			using Godot.FileAccess f = Godot.FileAccess.Open(Arquivo, Godot.FileAccess.ModeFlags.Read);
			if (f == null) return null;
			var retratos = new Dictionary<string, Visto>();
			LerRetratos430(f.GetBuffer((long)f.GetLength()), retratos);
			return retratos.TryGetValue(nome, out Visto visto) ? visto.Raca : null;
		}
		catch (System.Exception)
		{
			// (arquivo cortado ou de outra versao: pra bancada e "nao esta la")
		}
		return null;
	}

	/// <summary>Só bancada: uma memoria plantada, sem passar pelo fio nem pelo disco.</summary>
	public static void AnotarDeTeste(string nome, string raca, string genero, Appearance ap)
	{
		_carregado = true;
		_vistos[nome] = new Visto(raca, genero, ap);
	}

	/// <summary>Só bancada: esquece tudo (em memoria).</summary>
	public static void EsquecerDeTeste() { _carregado = true; _vistos.Clear(); }

	private static void Carregar()
	{
		if (_carregado) return;
		_carregado = true;
		if (!Godot.FileAccess.FileExists(Arquivo)) return;
		try
		{
			using Godot.FileAccess f = Godot.FileAccess.Open(Arquivo, Godot.FileAccess.ModeFlags.Read);
			if (f == null) return;
			LerRetratos430(f.GetBuffer((long)f.GetLength()), _vistos);
		}
		catch (System.Exception e)
		{
			// UM ARQUIVO VELHO OU CORROMPIDO NAO PODE DERRUBAR A ABA: a memoria comeca vazia e e refeita
			// conforme as pessoas passam pela tela.
			GD.PushWarning($"[vistos] nao li {Arquivo}: {e.Message} -- comecando do zero");
			_vistos.Clear();
		}
	}

	// (2026-12-18, o pedido 430) A memoria local pode ter varios personagens seguidos. Ler por versao para nao
	// consumir o comeco do nome seguinte como se fosse a paleta do retrato atual. A proxima gravacao usa a nova versao.
	internal static void LerRetratos430(byte[] dados, Dictionary<string, Visto> destino)
	{
		var r = new NetDataReader(dados);
		int versao = r.GetInt();
		if (versao is < 1 or > Versao) return;
		int n = r.GetInt();
		for (int i = 0; i < n; i++)
		{
			string nome = r.GetString(64);
			string raca = r.GetString(24);
			string genero = r.GetString(8);
			Appearance ap = versao == 1 ? r.GetAppearanceAntes430() : r.GetAppearance();
			if (versao > 2) ap.Jovem480 = r.GetBool();   // (2026-12-22, o pedido 481) o retrato de quem ainda nao e adulto
			if (versao > 3)   // (2026-12-23, o pedido 482) o tamanho escolhido, se ele ainda era bebe e se ja tinha o cabelo branco
			{
				byte corpo = r.GetByte();
				(ap.Tamanho, ap.Bebe, ap.CabeloDeVelho) = ((Jandirus.Core.Races.Tamanho)(corpo & 3), (corpo & 4) != 0, (corpo & 8) != 0);
			}
			destino[nome] = new Visto(raca, genero, ap);
		}
	}

	internal static byte[] GravarRetratos430(Dictionary<string, Visto> retratos)
	{
		var w = new NetDataWriter();
		w.Put(Versao);
		w.Put(retratos.Count);
		foreach ((string nome, Visto v) in retratos)
		{
			w.Put(nome); w.Put(v.Raca); w.Put(v.Genero);
			w.PutAppearance(v.Aparencia);
			w.Put(v.Aparencia.Jovem480);
			w.Put((byte)((int)v.Aparencia.Tamanho | (v.Aparencia.Bebe ? 4 : 0) | (v.Aparencia.CabeloDeVelho ? 8 : 0)));
		}
		return w.CopyData();
	}

	private static void Gravar()
	{
		byte[] dados = GravarRetratos430(_vistos);
		using Godot.FileAccess f = Godot.FileAccess.Open(Arquivo, Godot.FileAccess.ModeFlags.Write);
		if (f == null) return;
		f.StoreBuffer(dados);
		GravacoesDeTeste++;
	}
}
