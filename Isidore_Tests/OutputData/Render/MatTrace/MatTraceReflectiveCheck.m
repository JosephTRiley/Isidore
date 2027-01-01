% Data pushed by MatTraceReflective.cs
% Each map has one layer per ray in a pixel's ray tree:
% layer 1 = projector ray, layer 2 = its reflection
% inter = Intersection map
% depth = Ray travel to the intersection [m]
% cosIncImg = Cosine of the incidence angle
% rayRank = Ray rank + 1 (0 where the ray missed)
% u = U coordinates
% v = V coordinates
% id = ID of the body hit
% pos0 = Grid pixel axis 0 locations [m]
% pos1 = Grid pixel axis 1 locations [m]
% renderTime = Render time [ms]

% close all; % So I can run it from MatLab

%% Saves
save('MatTraceReflective')

%% Displays data, one figure per ray layer
maps = {inter, cosIncImg, rayRank, depth, u, v, id};
names = {'Intersection', 'cos(Incidence Angle)', 'Ray Rank', ...
    'Ray Travel', 'U', 'V', 'Body ID'};
for layer = 1:size(inter,3)
    figure('Name', sprintf('Ray %d (render %g ms)', layer, ...
        double(renderTime)));
    for cnt = 1:numel(maps)
        subplot(3,3,cnt)
        imagesc(pos0, pos1, maps{cnt}(:,:,layer));
        axis xy; axis image; colorbar;
        title(sprintf('%s, ray %d', names{cnt}, layer))
    end
end

%% Finishes drawing before control returns to the test
drawnow
