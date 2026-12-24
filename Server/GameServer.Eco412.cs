using Jandirus.Core.Forms;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using VisualDoEco = Jandirus.Core.Appearance.Appearance;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) So viajam os dados da aparencia e da escada de formas. A ficha, a conta e as tecnicas continuam com a pessoa.
	private sealed class ModeloEco412
	{
		public string Nome = "", Raca = "", Classe = "", Sangue = "", Genero = "", Porte = "";   // (2026-12-23, o pedido 482) o tamanho dele
		public int Idade;   // (2026-12-23, o pedido 482) e a idade: o mais forte que era crianca volta crianca. Zero = gravado antes dela
		public VisualDoEco Visual = new();
		public double BP, MaestriaDivina;
		public HashSet<int> Liberadas = [];
		public Dictionary<string, double> Maestrias = [];
	}

	private sealed class DueloEco412
	{
		public string[] Formas = [];
		public int Fase;
		public double BP;
		public long Inicio;
	}

	private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerPlayer, DueloEco412> _duelosEco412 = new();
	private ModeloEco412? _selecionadoEco412;

	private static ModeloEco412? MaiorEco412(IEnumerable<CharacterSave> dados)
	{
		bool desperto = false;
		CharacterSave? maior = null;
		foreach (var s in dados)
		{
			if (s.Ficha is not { } ficha || !double.IsFinite(ficha.BP) || ficha.BP <= 0 || s.Raca.Length == 0) continue;
			desperto |= ficha.godki?.awakened == true;
			if (maior == null || ficha.BP > maior.Ficha.BP) maior = s;
		}
		if (!desperto || maior == null) return null;
		return new ModeloEco412
		{
			Nome = maior.Nome, Raca = maior.Raca, Classe = maior.Ficha.Class, Sangue = maior.Ficha.SaiyanLineage,
			Genero = maior.Genero, Porte = maior.Porte, Idade = maior.Idade, BP = maior.Ficha.BP, Visual = maior.Visual.Copiar(),
			MaestriaDivina = maior.Ficha.godki?.mastery ?? 0, Liberadas = Catalogo.RedesDoSave(maior.FormasDespertadas),
			Maestrias = new(maior.Maestrias),
		};
	}

	// (2026-12-16, o pedido 412) A leitura de disco ocorre apenas no sorteio. Em fusao ou posse, o BP combinado nao vale como BP base.
	private IEnumerable<CharacterSave> ParticipantesDoWipe412()
	{
		if (_store == null) yield break;
		var online = new HashSet<(string, int)>();
		foreach (var p in Jogadores)
		{
			if (p.Slot < 0 || p.Conta.Length == 0 || ContaQueNaoCompete(p.Conta)) continue;
			if (EstaFundido(p.Id) || PosseDoTuffleDe(p.Id) != null || p.PersonagemConsumido) continue;
			online.Add((p.Conta.ToLowerInvariant(), p.Slot));
			yield return new CharacterSave
			{
				Nome = p.Name, Raca = p.Race, Genero = p.Genero, Porte = p.Porte, Idade = p.Idade, Ficha = p.Ficha, Visual = p.Visual,
				FormasDespertadas = [.. p.Forma.Liberadas.Where(id => id != p.FormaEmprestadaPeloRitual)],
				Maestrias = p.Forma.Maestria.ParaSave()
			};
		}
		foreach (var a in _store.Todas())
		{
			if (ContaQueNaoCompete(a.Conta)) continue;
			for (int i = 0; i < a.Slots.Length; i++)
				if (!online.Contains((a.Conta.ToLowerInvariant(), i)) && a.Slots[i] is { } s) yield return s;
		}
	}

	private bool PodeEco412()
	{
		_selecionadoEco412 = null;
		if (_moldes?.Get(VilaoAvulso.Molde) == null || _racas == null) return false;
		_selecionadoEco412 = MaiorEco412(ParticipantesDoWipe412());
		return _selecionadoEco412 != null;
	}

	private static string[] FasesEco412(string raca, IEnumerable<int> vistas, Func<string, double> multiplicador)
	{
		var liberadas = vistas.Select(id => Catalogo.PorRede((ushort)id))
			.Where(d => d != null && d.Id != Catalogo.IdBase && d.Linha != LinhaDeForma.Oozaru)
			.Select(d => d!.Id).Where(id => multiplicador(id) > 1).ToList();
		// (2026-12-16, o pedido 412) O Rose e do eco, inclusive nas classes que nao o aprendem nem pela escada divina.
		if (Catalogo.EhSaiyajin(raca)) liberadas.Add("rose");
		return liberadas.Distinct().OrderBy(multiplicador).ThenBy(id => Catalogo.Rede(id)).ToArray();
	}

	// (2026-12-16, o pedido 412) Sem o cerco aos cidadaos. A presa ja e um jogador de qualquer ponto do planeta, pelas regras de percepcao.
	private static void CacarComEco412(ServerPlayer n) => n.Papel!.DaSaga = true;

	// (2026-12-16, o pedido 412) O espelho grava o BP base. So o corpo do chefe dobra esse valor, uma vez por nascimento, inclusive na retomada.
	private static MoldeDeNpc MoldeDoEco412(ModeloEco412 e, MoldeDeNpc original)
	{
		var molde = original.Copiar();
		molde.Racas = [e.Raca];
		molde.Generos = [e.Genero];
		molde.Classe = e.Classe;
		molde.NomesPorRaca = [];
		molde.Nomes = [$"Reflexo de {e.Nome}"];
		molde.EscadaAutomatica = false;
		molde.AscendePorDecisao = false;
		molde.BpRelativo = 0;
		molde.BpMin = molde.BpMax = e.BP * 2;
		return molde;
	}

	private ServerPlayer? NascerEco412(ZoneKey z, Vec2 local)
	{
		if (!_m412.Frentes.TryGetValue(z.Hash, out var f) || _moldes?.Get(VilaoAvulso.Molde) is not { } original) return null;
		var e = f.Espelho ?? _selecionadoEco412;
		_selecionadoEco412 = null;
		if (e == null) return null;
		f.Espelho = e;
		_alterado412 = true;
		var molde = MoldeDoEco412(e, original);
		var n = NascerNpc(molde.Id, z, local, ++_lugarDosViloes, moldeDaSala: molde);
		if (n?.Papel == null) return null;
		n.Visual = e.Visual.Copiar();
		n.TamanhoDoRosto = Jandirus.Core.Races.Tamanhos.Da(e.Porte);
		n.IdadeDoRosto = e.Idade > 0 ? e.Idade : null;
		n.Class = n.Ficha.Class = e.Classe;
		n.Ficha.SaiyanLineage = e.Sangue;
		n.Ficha.godki = new GodKiState { awakened = true, mastery = Math.Max(33, e.MaestriaDivina) };
		n.Forma.Maestria.DoSave(e.Maestrias);
		n.Forma.Liberadas = [.. e.Liberadas];
		if (Catalogo.EhSaiyajin(e.Raca)) n.Forma.Liberar("rose");
		n.Ficha.KiDeChefe = true;
		EnsinarOVooAoNpc(n);
		CravarOPoder(n, molde.BpMax);
		AplicarForma(n);
		TrocarAparencias(n);
		var perfil = Perfil(n);
		var formas = FasesEco412(e.Raca, e.Liberadas, id => Catalogo.Multiplicador(id, n.Forma.Maestria, perfil));
		_duelosEco412.Add(n, new DueloEco412 { Formas = formas, BP = molde.BpMax });
		CacarComEco412(n);
		return n;
	}

	// (2026-12-16, o pedido 412) As escadas longas ocupam a mesma janela de 12 a 36 s. Se o dano adiantar varias etapas, so o Rose e obrigatorio.
	private static int ProximaDoEco412(DueloEco412 d, double vida, long agora)
	{
		int n = d.Formas.Length;
		if (d.Fase >= n) return -1;
		double ondas = Math.Max((100 - vida) / 20, (agora - d.Inicio) / 12000d);
		if (ondas < 1) return -1;
		int alvo = Math.Clamp((int)Math.Floor((ondas - 1) * (n - 1) / Math.Max(1, Math.Min(3, n) - 1)), 0, n - 1);
		if (alvo < d.Fase) return -1;
		int rose = Array.IndexOf(d.Formas, "rose");
		return rose >= d.Fase && rose < alvo ? rose : alvo;
	}

	private void TickEco412(ServerPlayer npc)
	{
		if (!_duelosEco412.TryGetValue(npc, out var d) || npc.Ficha.dead || npc.Ficha.KO) return;
		CravarOPoder(npc, d.BP);
		if (d.Inicio == 0 && !npc.Combate.EmBrigaComAlguem) return;
		long agora = NowMs();
		if (d.Inicio == 0) d.Inicio = agora;
		int proxima = ProximaDoEco412(d, npc.Ficha.HP, agora);
		if (EmCena(npc) || proxima < 0) return;
		if (npc.Oozaru != FormaOozaru.Nao) DesfazerOozaru(npc, "A fera recua diante do reflexo divino.");
		string antes = npc.Forma.Atual;
		string forma = d.Formas[proxima];
		d.Fase = proxima + 1;
		npc.Forma.Entrar(forma);
		AplicarForma(npc);
		AnunciarForma(npc, antes, forma, estreia: true);
	}
}
