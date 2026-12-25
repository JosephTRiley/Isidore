% Data pushed by ShapeTraceSphere.cs (render 3: a key-framed sphere
% that moves, rotates and resizes, with an alpha map)
% Each array has one frame per time step
% dArr = Depth maps
% cArr = Cosine of the incidence angle
% uArr = U coordinates
% vArr = V coordinates
% alphaMap = Alpha texture mapped on the sphere
% pos0 = Grid pixel axis 0 locations [m]
% pos1 = Grid pixel axis 1 locations [m]
% bfOffIdx = Frame (0-based) traced with back faces turned off

% close all; % So I can run it from MatLab

%% Saves
save('ShapeTraceSphere3')

%% Book-keeping
bfOffTag = double(bfOffIdx) + 1; % Handles 0/1 index arrays
nFrames = size(dArr,3);
nCols = ceil(nFrames/3);

%% Displays alpha map
figure
imagesc(alphaMap);
axis image;
colorbar
title('Alpha Map Texture')

%% Displays each map for all frames
maps = {dArr, cArr, uArr, vArr};
names = {'Depth', 'CosIncAng', 'U', 'V'};
for mIdx = 1:numel(maps)
    figure
    for idx = 1:nFrames
        subplot(3, nCols, idx)
        imagesc(pos0, pos1, maps{mIdx}(:,:,idx));
        axis xy;
        axis image;
        if idx == 1
            title(names{mIdx});
        end
        if idx == bfOffTag
            title('BackFace Off')
        end
        colorbar
    end
end

%% Finishes drawing before control returns to the test
drawnow
