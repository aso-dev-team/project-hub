# ダッシュボード実データ化に向けた Entity 差分設計

- 日付: 2026-07-04
- 対象: `api/Domain/Entities.cs` を中心とした Entity 差分、および関連する DbContext / Contract / サービス配置
- 補足: 本文の `EnsureCreated` 前提は古く、現在は migration で管理する。`Issue.Priority` は実装済み
- ゴール: ダッシュボード（`web/components/dashboard/`）のモックデータを本物の API で返せるようにするための不足 Entity と列の追加

## 背景

ダッシュボードの各ウィジェットは `mock-dashboard-data.ts` のモックに依存している。既存 Entity（Workspace → Team → Project → Issue の階層）と突き合わせると、以下が不足している。

| ウィジェット | 必要なもの | 既存 Entity での有無 |
| --- | --- | --- |
| スプリント進捗 / バーンダウン | Sprint（サイクル）と日次の残ポイント | 無し |
| カンバン / 高優先度タスク | Issue の見積り（storyPoints） | 無し |
| カンバン / 高優先度タスク | Issue の優先度（priority） | 無し |
| 最近のアクティビティ | Activity（誰が何をいつ）の履歴 | 無し |
| アクティビティ（コメント） | Comment | 無し |
| メトリクスサマリ | ステータス別集計 + トレンド | Issue から集計可、トレンドは履歴が必要 |

方針: ゼロから設計し直すのではなく、既存階層に不足 Entity を追加する差分設計とする。

## 設計判断のサマリ

| 論点 | 決定 | 理由 |
| --- | --- | --- |
| Sprint の帰属 | Team 単位 | Linear の Cycle と同じ思想。複数 Project を横断でき、チームの稼働を測るのに向く |
| Activity のモデリング | 単一イベントログ | 追記専用の時系列フィードとして素直で、トレンド算出にも使える |
| priority の型 | 数値 enum（int） | ソート順が自然に決まる。表示ラベル / 色はフロントでマッピング |
| 見積りの内部名 | `Estimate` | Linear 慣習に合わせる。フロントの `storyPoints` へは Contract 層でマッピング |
| Activity の生成箇所 | CommandService 内で明示生成 | 既存の Command / Query 分離と整合。アクター特定や type 判定を制御しやすい |
| 履歴系データの供給 | Activity ログから算出 | 追加テーブルなし。プロトタイプには十分な近似 |

## 全体像（ER）

```mermaid
erDiagram
    Workspace ||--o{ Team : has
    Team ||--o{ Project : has
    Team ||--o{ Sprint : "has (新規)"
    Team ||--o{ TeamMembership : has
    UserAccount ||--o{ TeamMembership : has
    Project ||--o{ BoardStatus : has
    Project ||--o{ Label : has
    Project ||--o{ Issue : has
    Sprint |o--o{ Issue : "assigned (nullable)"
    Issue ||--o{ IssueLabel : has
    Label ||--o{ IssueLabel : has
    Issue ||--o{ Comment : "has (新規)"
    Issue ||--o{ Activity : "has (新規)"
    UserAccount ||--o{ Comment : authors
    UserAccount ||--o{ Activity : acts
    Comment |o--o| Activity : "commented 型のみ参照"
    UserAccount ||--o{ Issue : "assignee (nullable)"
    UserAccount ||--o{ PersonalAccessToken : has
```

要点:

- `Sprint` は `Team` に属し、`Issue.SprintId`（nullable）で緩く紐づく。未割当 Issue を許容する。
- `Comment` は `Issue` に属し、`AuthorUserId` で `UserAccount` を参照する。
- `Activity` は「誰が（Actor）・いつ・どの Issue に・何を（Type）」した記録。`commented` 型のときだけ `CommentId` を持ち、ステータス遷移系の型は `FromStatusKey` / `ToStatusKey` を持つ。
- 集計値（totalPoints・残ポイント・トレンド）は一切保持せず、Issue と Activity から都度算出する。

## Entity 定義

既存 `Entities.cs` の命名規約（`string Id`、`XxxId` 外部キー、navigation プロパティ、`DateTimeOffset`）に合わせる。

### Issue（既存に 3 列追加）

```csharp
public int Priority { get; set; }          // 0=None, 1=Urgent, 2=High, 3=Medium, 4=Low
public int? Estimate { get; set; }         // storyPoints。未見積りは null
public string? SprintId { get; set; }      // 未割当は null
public Sprint? Sprint { get; set; }
```

- `Priority` は DB 上 int。C# 側は `IssuePriority` enum を定義して意味を明示する。
- フロントの `storyPoints` は `Estimate` にマッピングする（Contract 層で吸収）。

### Sprint（新規）

```csharp
public sealed class Sprint
{
    public string Id { get; set; } = string.Empty;
    public string TeamId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;          // 例: "スプリント 12"
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }                // targetDate に相当
    public string State { get; set; } = "planned";            // "planned" | "active" | "completed"
    public Team Team { get; set; } = null!;
    public List<Issue> Issues { get; } = [];
}
```

- `totalPoints` / `completedPoints` / `remainingDays` は保持せず、Issues と現在日から算出する。
- `State` は既存 Issue.State と同じ文字列キー慣習に合わせる。

### Comment（新規）

```csharp
public sealed class Comment
{
    public string Id { get; set; } = string.Empty;
    public string IssueId { get; set; } = string.Empty;
    public string AuthorUserId { get; set; } = string.Empty;
    public string BodyHtml { get; set; } = string.Empty;      // DescriptionHtml と同じ HTML 保持方針
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Issue Issue { get; set; } = null!;
    public UserAccount Author { get; set; } = null!;
}
```

### Activity（新規・単一イベントログ）

```csharp
public sealed class Activity
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;          // "created" | "started" | "completed" | "moved" | "commented"
    public string ActorUserId { get; set; } = string.Empty;
    public string IssueId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    // ステータス遷移系（started / completed / moved）でのみ使用
    public string? FromStatusKey { get; set; }
    public string? ToStatusKey { get; set; }

    // commented でのみ使用
    public string? CommentId { get; set; }

    public UserAccount Actor { get; set; } = null!;
    public Issue Issue { get; set; } = null!;
    public Comment? Comment { get; set; }
}
```

### UserAccount（逆参照を追加）

```csharp
public List<Comment> Comments { get; } = [];
public List<Activity> Activities { get; } = [];
```

## DbContext 設定

既存の Fluent 設定パターン（`HasMaxLength` / `HasIndex` / `HasOne...WithMany` / `OnDelete`）に合わせて `DbSet<Sprint>` / `DbSet<Comment>` / `DbSet<Activity>` と設定を追加する。

| Entity | 主なインデックス | OnDelete 方針 |
| --- | --- | --- |
| `Sprint` | `(TeamId, State)` | Team→Cascade。Issue.SprintId は Sprint 削除時 SetNull |
| `Comment` | `(IssueId, CreatedAt)` | Issue→Cascade、Author→Restrict（著者必須のため） |
| `Activity` | `(IssueId, CreatedAt)`, `(Type, CreatedAt)` | Issue→Cascade、Actor→Restrict、Comment→SetNull |

`Issue` 追記分: `Priority`(int)、`Estimate`(int?)、`SprintId`(nullable + index) と Sprint への FK。

## 集計・算出ロジック（Query 層）

履歴テーブルを持たない代わりに、`DashboardQueryService`（新規、`BoardQueryService` と同列）で算出する。

### メトリクスサマリ（現在値）

`Issue` を `StatusKey` ごとに COUNT。todo / in-progress / review / completed の 4 区分。

### メトリクスのトレンド

直近 N 日（例: 7 日）の `Activity` を使う。厳密な過去状態の復元はせず、プロトタイプ相応の近似で出す。

- 例: 「完了 +8」→ 期間内の `type=completed` Activity 件数
- 例: 「未着手 -5」→ 期間内に todo から出た（`FromStatusKey=todo`）Activity 件数

### バーンダウン

対象 Sprint について:

- `totalPoints` = Sprint に割当てられた Issue の `Estimate` 合計
- 各日 `d` の `ideal` = `totalPoints × (1 − 経過日 / 総日数)`（直線）
- 各日 `d` の `actual` = `totalPoints −（d の終わりまでに completed になった Issue の Estimate 合計）`
  - 「d までに completed」は `Activity(type=completed, CreatedAt ≤ d 末)` から判定

### スプリント進捗

- `completedPoints` = completed 状態の Issue の Estimate 合計
- `remainingDays` = `EndsAt − 現在日`（負値も許容。モックの `-19` と整合）

## Contract / サービス配置

### Contract（`ApiContracts.cs` に追記）

既存 `BoardResponse` の構成に倣い、ダッシュボード用 Response 群を追加する。

- `DashboardResponse`（sprint / burndown / metrics / recentActivity / kanban を内包）
- `SprintProgressResponse` / `BurndownPointResponse` / `MetricSummaryResponse` / `ActivityResponse` など
- `Estimate → storyPoints` のマッピングは `ApiMappings.cs` で吸収し、フロント名との差はここだけに閉じる

### サービス / エンドポイント

- read: `DashboardQueryService`（新規）に集計ロジックを集約 → `DashboardController`（`BoardController` と同列・新規）
- write: `IssueCommandService` の create / move / comment 処理内で `Activity` を明示追記（AGENTS.md の「read=Query / write=Command」方針に整合）
- endpoint: `GET /api/dashboard` 相当を新設（既存エンドポイントは非破壊）

### Seed

`AppDbSeeder` にモック相当のデータを追加する。

- アクティブな Sprint（"スプリント 12" 相当、期間・対象 Issue 割当あり）
- `Estimate` / `Priority` 付きの Issue
- Activity（completed / started / commented / moved の 4 型を含む）
- Comment（commented Activity に対応する実体）

`EnsureCreated` + seed 前提を踏襲する。

## 影響範囲と互換性

- DB スキーマ変更: `Issue` に 3 列追加 + テーブル 3 つ追加。migration ベースではなく `EnsureCreated` 前提のため、開発 DB は再作成（リセット）が必要。
- public API: `GET /api/dashboard` 相当を新設。既存エンドポイントの request / response は変更しない（非破壊）。
- フロント: 各ウィジェットの Props 型はモックと同形を維持し、取得元をモックから API（TanStack Query hook）へ差し替える想定。差し替え自体は本設計のスコープ外。

## スコープ外

- 過去状態の厳密な復元（イベントソーシング的な再構築）
- 日次スナップショットテーブルの導入
- ダッシュボードのウィジェット配置永続化（レイアウト保存）
- フロント側の hook / API クライアント実装の詳細
